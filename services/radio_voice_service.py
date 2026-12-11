"""Shared offline radio voice pool. One model/worker, separate small voice prompts."""
import argparse,hashlib,io,json,os,re,sys,time,threading,wave,gc
from collections import OrderedDict
from concurrent.futures import ThreadPoolExecutor,TimeoutError as FutureTimeoutError
from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer
from pathlib import Path
VERSION='0.1.9.9'
CRITICAL=('mayday','missile','incoming','danger','cleared','runway','takeoff','landing','eject','break','emergency','fire','attack','support')

def add_hesitation(text,enabled):
    if not enabled or any(term in text.lower() for term in CRITICAL):return text
    filler='uh' if int(hashlib.sha256(text.encode()).hexdigest()[:8],16)%3 else 'um'
    station=re.search(r'\b(?:overwatch|overlord)\b[,.]?\s*',text,re.I)
    if station:return text[:station.end()].rstrip()+' '+filler+', '+text[station.end():].lstrip()
    commas=[m.end() for m in re.finditer(',',text)]
    pos=commas[1] if len(commas)>1 else (text.find('.')+1 if '.' in text else 0)
    return text[:pos]+' '+filler+', '+text[pos:].lstrip() if pos else text

def normalize(text):
    aliases={'zero':'0','one':'1','two':'2','three':'3','four':'4','five':'5','six':'6','seven':'7','eight':'8','nine':'9','niner':'9','takin':'taking'}
    return [aliases.get(w,w) for w in re.findall(r'[a-z]+|\d+',text.lower()) if w not in ('uh','um','a','the','this','is')]

class VoiceService:
    def __init__(self,workspace,bundle,device='auto',cpu_model=None,cache_root=None):
        self.workspace=workspace;self.bundle=bundle
        self.lock=threading.Lock();self.slot=threading.BoundedSemaphore(3)
        self.worker=ThreadPoolExecutor(max_workers=1,thread_name_prefix='radio-voice-gpu')
        self.status='loading';self.error=None;self.cache=OrderedDict();self.voices={};self.last=None
        self.requested_device=device;self.device=None;self.cpu_model=cpu_model;self.cache_root=cache_root;self.fallback_reason=''
    def start(self):self.worker.submit(self._load)
    def _load(self):
        try:
            paths=[self.workspace/'deps']
            if self.requested_device!='cpu':paths.append(self.workspace/'overlord-cuda-runtime')
            paths += [self.workspace/'torch-cpu',self.workspace/'radio-voice-deps',self.bundle,self.workspace]
            sys.path[:0]=[str(p) for p in paths if p.is_dir()]
            os.environ.update(HF_HOME=str(Path(os.environ.get('LOCALAPPDATA',self.workspace))/'OVERWATCH/model-cache'),HF_HUB_OFFLINE='1',TRANSFORMERS_OFFLINE='1',TOKENIZERS_PARALLELISM='false')
            import torch
            from safetensors import safe_open
            from safetensors.torch import load_file
            from qwen_tts import Qwen3TTSModel,VoiceClonePromptItem
            from faster_whisper import WhisperModel
            torch.set_num_threads(2);torch.set_num_interop_threads(1)
            try:available=torch.cuda.is_available() if self.requested_device!='cpu' else False
            except Exception:available=False
            self.device='cuda:0' if available and self.requested_device!='cpu' else 'cpu'
            if self.device=='cpu':self.slot=threading.BoundedSemaphore(1)
            if self.requested_device=='cuda' and not available:raise RuntimeError('CUDA voice unavailable; choose auto or cpu for CPU speech.')
            def load_model():return Qwen3TTSModel.from_pretrained(str(self.workspace/'clone-model'),device_map=self.device,dtype=torch.bfloat16 if self.device!='cpu' else torch.float32,attn_implementation='sdpa',local_files_only=True)
            try:self.model=load_model()
            except Exception as exc:
                if self.device=='cpu' or self.requested_device!='auto':raise
                self.model=None;gc.collect();self.device='cpu';self.slot=threading.BoundedSemaphore(1);self.fallback_reason='GPU clone loading failed: '+str(exc);self.model=load_model()
            self.fast=None
            if self.device!='cpu':
                try:
                    from fast_code_predictor import install
                    self.fast=install(self.model)
                except Exception as exc:print('Optional CUDA voice optimization unavailable; retaining normal model inference:',repr(exc),flush=True)
            definitions=json.loads((self.bundle/'voices.json').read_text())
            for name,entry in definitions.items():
                profile=(self.bundle/entry['profile']).resolve()
                if self.bundle not in profile.parents:raise ValueError('Profile is outside bundle')
                tensors=load_file(str(profile),device=self.device)
                with safe_open(str(profile),framework='pt') as f:metadata=f.metadata()
                conditioned='reference_codes' in tensors
                prompt=[VoiceClonePromptItem(ref_code=tensors.get('reference_codes'),ref_spk_embedding=tensors['speaker_embedding'],x_vector_only_mode=not conditioned,icl_mode=conditioned,ref_text=metadata.get('reference_text') if conditioned else None)]
                self.voices[name]={'prompt':prompt,'seed':entry['seed'],'pitch':entry.get('pitch_semitones',0),'fingerprint':hashlib.sha256(profile.read_bytes()+json.dumps(entry,sort_keys=True).encode()+b'pool-cleanup-v1').hexdigest()}
            if self.cpu_model:snapshot=self.cpu_model
            elif (self.workspace/'models/base.en/model.bin').is_file():snapshot=self.workspace/'models/base.en'
            else:
                speech_root=Path(os.environ['LOCALAPPDATA'])/'RadioChatter/cache/huggingface/hub/models--Systran--faster-whisper-base.en/snapshots'
                snapshot=next((p.parent for p in speech_root.glob('*/model.bin')),None)
                if snapshot is None:raise RuntimeError('Offline voice cleanup model missing: install bundled base.en.')
            self.asr=WhisperModel(str(snapshot),device='cpu',compute_type='int8',cpu_threads=2,local_files_only=True)
            self.disk=self.cache_root or self.workspace/'radio-pool-wav-cache';self.disk.mkdir(parents=True,exist_ok=True)
            self.synthesize('overlord','Falcon one one, Overwatch. Solid copy.',False)
            with self.lock:self.status='ok'
            print(f'Radio Voices ready: {len(self.voices)} profiles, one shared model on {self.device}.',flush=True)
        except Exception as exc:
            with self.lock:self.status='error';self.error=str(exc)
            print('Voice startup failed:',repr(exc),flush=True)
    def key(self,voice,text,hesitations):
        return hashlib.sha256((self.voices[voice]['fingerprint']+'\n'+text+'\n'+str(hesitations)).encode()).hexdigest()
    def cached(self,voice,text,hesitations):
        if self.status!='ok':return None
        key=self.key(voice,text,hesitations)
        with self.lock:
            data=self.cache.get(key)
            if data is not None:self.cache.move_to_end(key)
        if data is None:
            path=self.disk/(key+'.wav')
            if path.is_file():data=path.read_bytes()
        return data
    def prepare(self,audio,rate,text):
        import numpy as np
        from scipy.signal import resample_poly
        from difflib import SequenceMatcher
        from faster_whisper.vad import get_speech_timestamps,VadOptions
        import math
        gcd=math.gcd(rate,16000);resampled=resample_poly(audio,16000//gcd,rate//gcd).astype(np.float32)
        segments,_=self.asr.transcribe(resampled,beam_size=3,word_timestamps=True,condition_on_previous_text=False,vad_filter=True,vad_parameters={'min_silence_duration_ms':300,'speech_pad_ms':150,'min_speech_duration_ms':100})
        segments=list(segments);words=[w for s in segments for w in s.words]
        if not words:raise RuntimeError('No spoken words detected')
        heard=' '.join(w.word for w in words);target=normalize(text)
        similarity=SequenceMatcher(None,target,normalize(heard)).ratio()
        if similarity<.5:raise RuntimeError(f'Speech content check failed ({similarity:.2f})')
        # Trim after the intended final word when an adequate complete match exists.
        ending=None
        if target:
            for i,w in enumerate(words):
                if i<max(1,int(len(target)*.45)) or not normalize(w.word) or normalize(w.word)[-1]!=target[-1]:continue
                if SequenceMatcher(None,target,normalize(' '.join(v.word for v in words[:i+1]))).ratio()>=.65:
                    ending=i;break
        if ending is not None:words=words[:ending+1]
        vad=get_speech_timestamps(resampled,VadOptions(speech_pad_ms=100,min_silence_duration_ms=300),sampling_rate=16000)
        begin=max(0,min(float(words[0].start)-.18,(vad[0]['start']/16000-.6) if vad else 0))
        if begin<.6:begin=0
        end=min(len(audio)/rate,float(words[-1].end)+.2)
        removals=[]
        for a,b in zip(words,words[1:]):
            if b.start-a.end>1.8:removals.append((int((a.end+.34)*rate),int((b.start-.34)*rate)))
        first=int(begin*rate);last=int(end*rate);cursor=first;parts=[]
        for left,right in removals:
            if first<=left<right<=last:parts.append(audio[cursor:left]);cursor=right
        parts.append(audio[cursor:last]);prepared=np.concatenate(parts).copy()
        if len(prepared)<rate*.3:raise RuntimeError('Prepared speech too short')
        # Four-ms edge fades, in the retained word padding.
        fade=min(int(rate*.004),len(prepared)//2)
        prepared[:fade]*=np.linspace(0,1,fade);prepared[-fade:]*=np.linspace(1,0,fade)
        return prepared,{'asr_similarity':round(similarity,3),'leading_removed':round(begin,3),'shortened_pauses':len(removals),'recognized_text':heard.strip()}
    @staticmethod
    def lower_pitch(audio,rate,semitones):
        if not semitones:return audio
        import av,numpy as np
        ratio=2**(semitones/12);graph=av.filter.Graph()
        source=graph.add_abuffer(sample_rate=rate,format='fltp',layout='mono',time_base=f'1/{rate}')
        pitch=graph.add('asetrate',str(round(rate*ratio)));resample=graph.add('aresample',str(rate));tempo=graph.add('atempo',str(1/ratio));sink=graph.add('abuffersink')
        source.link_to(pitch);pitch.link_to(resample);resample.link_to(tempo);tempo.link_to(sink);graph.configure()
        frame=av.AudioFrame.from_ndarray(audio.reshape(1,-1),format='fltp',layout='mono');frame.sample_rate=rate;frame.pts=0
        source.push(frame);source.push(None);parts=[]
        while True:
            try:parts.append(sink.pull().to_ndarray().reshape(-1))
            except (av.error.EOFError,av.error.BlockingIOError):break
        result=np.concatenate(parts)
        return np.pad(result,(0,max(0,len(audio)-len(result))))[:len(audio)].astype(np.float32)
    def synthesize(self,voice,text,hesitations):
        import torch,numpy as np
        entry=self.voices[voice];key=self.key(voice,text,hesitations);path=self.disk/(key+'.wav')
        if path.is_file():return path.read_bytes()
        spoken=add_hesitation(text,hesitations)
        torch.manual_seed(entry['seed']);limit=min(190,max(90,int((len(spoken.split())/1.5+2.5)*12.5)))
        if self.device!='cpu':torch.cuda.synchronize()
        start=time.monotonic()
        wavs,rate=self.model.generate_voice_clone(text=spoken,language='English',voice_clone_prompt=entry['prompt'],max_new_tokens=limit,temperature=.65,subtalker_temperature=.65)
        if self.device!='cpu':torch.cuda.synchronize()
        audio=np.asarray(wavs[0],dtype=np.float32);duration=len(audio)/rate
        if not np.isfinite(audio).all() or not .3<duration<15.5 or np.sqrt(np.mean(audio*audio))<.018:raise RuntimeError('Invalid or near-silent generated speech')
        if duration>=(limit-3)/12:raise RuntimeError('Possible truncated generation rejected')
        audio,cleanup=self.prepare(audio,rate,spoken)
        audio=self.lower_pitch(audio,rate,entry['pitch']);peak=float(abs(audio).max())
        if peak>=1:audio*=.98/peak
        stream=io.BytesIO()
        with wave.open(stream,'wb') as w:w.setnchannels(1);w.setsampwidth(2);w.setframerate(rate);w.writeframes((audio*32767).astype('<i2').tobytes())
        data=stream.getvalue();elapsed=round(time.monotonic()-start,3)
        with self.lock:
            self.cache[key]=data;self.cache.move_to_end(key)
            while len(self.cache)>192:self.cache.popitem(last=False)
            self.last={'voice':voice,'seconds_to_generate':elapsed,'spoken_text':spoken,'audio_seconds':round(len(audio)/rate,3),**cleanup}
        temporary=path.with_suffix('.tmp');temporary.write_bytes(data);temporary.replace(path)
        print(json.dumps(self.last),flush=True);return data

def handler_for(service):
    class Handler(BaseHTTPRequestHandler):
        def log_message(self,*args):pass
        def send(self,status,data,kind='application/json'):
            if isinstance(data,dict):data=json.dumps(data).encode()
            try:
                self.send_response(status);self.send_header('Content-Type',kind);self.send_header('Content-Length',str(len(data)));self.end_headers();self.wfile.write(data)
            except ConnectionError:pass
        def do_GET(self):
            if self.path!='/health':self.send(404,{'error':'Not found'});return
            with service.lock:state={'status':service.status,'error':service.error,'pool_version':VERSION,'voices':sorted(service.voices),'device':service.device,'fallback_reason':service.fallback_reason,'last':service.last,'cache_entries':len(service.cache)}
            self.send(200 if state['status']=='ok' else 503,state)
        def do_POST(self):
            if self.path!='/speak':self.send(404,{'error':'Not found'});return
            try:
                length=int(self.headers.get('Content-Length','0'))
                if not 0<length<=16384:raise ValueError('Invalid request length')
                payload=json.loads(self.rfile.read(length))
                if not isinstance(payload,dict):raise ValueError('Expected JSON object')
                text=payload.get('text','');voice=payload.get('voice','overlord');hesitations=payload.get('hesitations',False)
                if not isinstance(text,str) or not 1<=len(text.strip())<=220:raise ValueError('Text must contain 1–220 characters')
                if not isinstance(voice,str):raise ValueError('Voice must be a string')
                if not isinstance(hesitations,bool):raise ValueError('hesitations must be boolean')
                text=text.strip()
            except (ValueError,TypeError,json.JSONDecodeError) as exc:self.send(400,{'error':str(exc)});return
            if service.status!='ok':self.send(503,{'error':'Radio voices are loading'});return
            if voice not in service.voices:self.send(400,{'error':'Unknown assigned voice'});return
            data=service.cached(voice,text,hesitations)
            if data is not None:self.send(200,data,'audio/wav');return
            if not service.slot.acquire(blocking=False):self.send(503,{'error':'Voice queue full; fallback available'});return
            try:future=service.worker.submit(service.synthesize,voice,text,hesitations)
            except Exception:
                service.slot.release();raise
            future.add_done_callback(lambda _done:service.slot.release())
            try:self.send(200,future.result(timeout=55),'audio/wav')
            except FutureTimeoutError:self.send(503,{'error':'Assigned voice generation took too long; recorded clarification remains available'})
            except Exception as exc:
                print('Voice request rejected:',voice,str(exc),flush=True);self.send(503,{'error':str(exc)})
    return Handler

if __name__=='__main__':
    from server import watch_game_owner
    watch_game_owner()
    parser=argparse.ArgumentParser();parser.add_argument('--workspace',type=Path,required=True);parser.add_argument('--bundle',type=Path,required=True);parser.add_argument('--port',type=int,default=5076)
    parser.add_argument('--device',choices=('auto','cpu','cuda'),default='auto');parser.add_argument('--cpu-model',type=Path);parser.add_argument('--cache-root',type=Path)
    args=parser.parse_args();service=VoiceService(args.workspace.resolve(),args.bundle.resolve(),args.device,args.cpu_model,args.cache_root)
    try:server=ThreadingHTTPServer(('127.0.0.1',args.port),handler_for(service))
    except OSError:
        print('The voice port is already in use. Close the old Overlord/Radio Voices window, then start this launcher again.',flush=True);raise SystemExit(1)
    service.start()
    try:server.serve_forever()
    except KeyboardInterrupt:pass
    finally:server.server_close();service.worker.shutdown(wait=True)
