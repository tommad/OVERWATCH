"""Opt-in localhost AWACS voice service; existing Pocket TTS/STT is left alone."""
import argparse,hashlib,io,json,os,sys,time,threading,wave,gc
from collections import OrderedDict
from concurrent.futures import ThreadPoolExecutor
from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer
from pathlib import Path

class VoiceService:
    def __init__(self, workspace, device='auto', profile=None, cache_root=None):
        self.workspace=workspace
        self.lock=threading.Lock();self.slot=threading.BoundedSemaphore(1)
        self.worker=ThreadPoolExecutor(max_workers=1,thread_name_prefix='overlord-gpu')
        self.status='loading';self.error=None;self.cache=OrderedDict();self.model=None;self.prompt=None
        self.last_seconds=None;self.requested_device=device;self.device=None;self.fallback_reason='';self.profile=profile;self.cache_root=cache_root
    def start(self):self.worker.submit(self._load)
    def _load(self):
        try:
            # Explicit portable CPU dependencies take priority in CPU packs;
            # retained development CUDA packages remain a separate opt-in path.
            paths=[self.workspace/'deps']
            if self.requested_device=='cpu':paths.append(self.workspace/'torch-cpu')
            else:paths.extend([self.workspace/'overlord-cuda-runtime',self.workspace/'torch-cpu'])
            for folder in reversed(paths):
                if folder.is_dir():sys.path.insert(0,str(folder))
            sys.path.insert(0,str(self.workspace))
            os.environ['HF_HOME']=str(self.workspace/'hf-clone-cache')
            os.environ['HF_HUB_OFFLINE']='1';os.environ['TRANSFORMERS_OFFLINE']='1';os.environ['TOKENIZERS_PARALLELISM']='false'
            import torch
            from safetensors import safe_open
            from safetensors.torch import load_file
            from qwen_tts import Qwen3TTSModel,VoiceClonePromptItem
            torch.set_num_threads(2);torch.set_num_interop_threads(1)
            try:gpu_available=torch.cuda.is_available() if self.requested_device!='cpu' else False
            except Exception:gpu_available=False
            self.device='cuda:0' if self.requested_device!='cpu' and gpu_available else 'cpu'
            if self.requested_device=='cuda' and not gpu_available:raise RuntimeError('Requested CUDA clone voice is unavailable. Select auto or cpu for the CPU voice profile.')
            def load_model():
                return Qwen3TTSModel.from_pretrained(str(self.workspace/'clone-model'),device_map=self.device,dtype=torch.bfloat16 if self.device!='cpu' else torch.float32,attn_implementation='sdpa',local_files_only=True)
            try:self.model=load_model()
            except Exception as exc:
                if self.device=='cpu' or self.requested_device!='auto':raise
                self.model=None;gc.collect();self.device='cpu';self.fallback_reason='GPU voice load failed: '+str(exc)
                self.model=load_model()
            if self.device!='cpu':
                try:
                    from fast_code_predictor import install
                    self.fast=install(self.model)
                except Exception as exc:
                    self.fast=None;print('CUDA voice optimization unavailable; retaining normal model inference:',repr(exc),flush=True)
            else:self.fast=None
            profile=self.profile or self.workspace.parent/'outputs/overlord-voice-experiment/overlord-light-cleanup-profile.safetensors'
            tensors=load_file(str(profile),device=self.device)
            with safe_open(str(profile),framework='pt') as f:metadata=f.metadata()
            self.prompt=[VoiceClonePromptItem(ref_code=tensors['reference_codes'],ref_spk_embedding=tensors['speaker_embedding'],x_vector_only_mode=False,icl_mode=True,ref_text=metadata['reference_text'])]
            self.fingerprint=hashlib.sha256(profile.read_bytes()+b'cached-codec-v2-seed143').hexdigest()
            self.disk=self.cache_root or self.workspace/'overlord-wav-cache';self.disk.mkdir(parents=True,exist_ok=True)
            self.synthesize('Falcon one one, Overwatch. Solid copy.')
            with self.lock:self.status='ok'
            print(f'Overlord voice ready on {self.device}. Model memory is released when this owned process exits.',flush=True)
        except Exception as exc:
            with self.lock:self.status='error';self.error=str(exc)
            print('Overlord startup failed:',repr(exc),flush=True)
    def key(self,text):return hashlib.sha256((self.fingerprint+'\n'+text).encode()).hexdigest()
    def cached(self,text):
        if self.status!='ok':return None
        key=self.key(text)
        with self.lock:
            audio=self.cache.get(key)
            if audio is not None:self.cache.move_to_end(key)
        if audio is None:
            path=self.disk/(key+'.wav')
            if path.is_file():audio=path.read_bytes()
        return audio
    def synthesize(self,text):
        import torch,numpy as np
        key=self.key(text)
        path=self.disk/(key+'.wav')
        if path.is_file():return path.read_bytes()
        torch.manual_seed(143)
        limit=min(150,max(65,int((len(text.split())/1.6+2)*12.5)))
        if self.device!='cpu':torch.cuda.synchronize()
        started=time.monotonic()
        wavs,rate=self.model.generate_voice_clone(text=text,language='English',voice_clone_prompt=self.prompt,max_new_tokens=limit,temperature=.65,subtalker_temperature=.65)
        if self.device!='cpu':torch.cuda.synchronize()
        audio=np.asarray(wavs[0],dtype=np.float32);seconds=len(audio)/rate
        elapsed=time.monotonic()-started
        if not np.all(np.isfinite(audio)) or not .25<=seconds<=12 or np.sqrt(np.mean(audio*audio))<.04:
            raise RuntimeError('Rejected invalid, excessively long, or near-silent generated speech.')
        # Hitting the token bound can mean the line was cut off. Reject instead of playing it.
        if seconds >= (limit-3)/12:raise RuntimeError('Rejected possible truncated generation.')
        peak=float(np.max(np.abs(audio)))
        if peak>=1:audio*=.98/peak
        stream=io.BytesIO()
        with wave.open(stream,'wb') as w:
            w.setnchannels(1);w.setsampwidth(2);w.setframerate(rate);w.writeframes((audio*32767).astype('<i2').tobytes())
        data=stream.getvalue()
        with self.lock:
            self.last_seconds=round(elapsed,3);self.cache[key]=data;self.cache.move_to_end(key)
            while len(self.cache)>64:self.cache.popitem(last=False)
        temporary=path.with_suffix('.tmp');temporary.write_bytes(data);temporary.replace(path)
        print(f'Generated {seconds:.2f}s of speech in {elapsed:.2f}s; {text}',flush=True)
        return data

def handler_for(service):
    class Handler(BaseHTTPRequestHandler):
        def log_message(self,*args):pass
        def send(self,status,data,kind='application/json'):
            if isinstance(data,dict):data=json.dumps(data).encode()
            self.send_response(status);self.send_header('Content-Type',kind);self.send_header('Content-Length',str(len(data)));self.end_headers()
            try:self.wfile.write(data)
            except (BrokenPipeError,ConnectionResetError):pass
        def do_GET(self):
            if self.path!='/health':self.send(404,{'error':'Not found'});return
            with service.lock:state={'status':service.status,'error':service.error,'voice':'overlord','device':service.device,'fallback_reason':service.fallback_reason,'last_generation_seconds':service.last_seconds,'cached_entries':len(service.cache)}
            self.send(200 if state['status']=='ok' else 503,state)
        def do_POST(self):
            if self.path!='/speak':self.send(404,{'error':'Not found'});return
            try:
                length=int(self.headers.get('Content-Length','0'))
                if not 0<length<=16384:raise ValueError('Invalid request length')
                payload=json.loads(self.rfile.read(length))
                if not isinstance(payload,dict):raise ValueError('Expected JSON object')
                text=payload.get('text','')
                if not isinstance(text,str) or not 1<=len(text.strip())<=200:raise ValueError('Text must contain 1–200 characters')
                text=text.strip()
                if payload.get('voice','overlord')!='overlord':raise ValueError('Unsupported voice')
            except (ValueError,TypeError,json.JSONDecodeError) as exc:self.send(400,{'error':str(exc)});return
            if service.status!='ok':self.send(503,{'error':'Overlord voice not ready'});return
            cached=service.cached(text)
            if cached is not None:self.send(200,cached,'audio/wav');return
            if not service.slot.acquire(blocking=False):self.send(503,{'error':'Overlord voice busy; use normal AWACS fallback'});return
            try:
                audio=service.worker.submit(service.synthesize,text).result()
                self.send(200,audio,'audio/wav')
            except Exception as exc:self.send(503,{'error':str(exc)})
            finally:service.slot.release()
    return Handler

if __name__=='__main__':
    # Use the same owner lifetime as recognition: the clone process must not
    # retain model RAM/VRAM after the game which launched it has exited.
    from server import watch_game_owner
    watch_game_owner()
    parser=argparse.ArgumentParser();parser.add_argument('--workspace',type=Path,required=True);parser.add_argument('--port',type=int,default=5076)
    parser.add_argument('--device',choices=('auto','cpu','cuda'),default='auto');parser.add_argument('--profile',type=Path);parser.add_argument('--cache-root',type=Path)
    args=parser.parse_args();service=VoiceService(args.workspace.resolve(),args.device,args.profile,args.cache_root)
    server=ThreadingHTTPServer(('127.0.0.1',args.port),handler_for(service));service.start()
    try:server.serve_forever()
    except KeyboardInterrupt:pass
    finally:server.server_close();service.worker.shutdown(wait=True)
