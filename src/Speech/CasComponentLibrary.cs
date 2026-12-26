using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
namespace Overwatch.Speech
{
    // Metadata is loaded once. PCM decoding/checksums only run on the voice worker.
    internal sealed partial class CasComponentLibrary
    {
        internal static CasComponentLibrary Current=new CasComponentLibrary();
        internal static volatile bool Enabled=true;
        private sealed class Part {internal string Key,Text,File,Hash,Contour; internal Func<ClipData> LocalClip;}
        private readonly Dictionary<string,Part> _parts=new Dictionary<string,Part>(StringComparer.Ordinal);
        private readonly Dictionary<string,string> _phrases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string,string> _locationAliases=new Dictionary<string,string>(StringComparer.Ordinal);
        private readonly Dictionary<string,Part[]> _plans=new Dictionary<string,Part[]>(StringComparer.Ordinal);
        private readonly LinkedList<string> _order=new LinkedList<string>();
        private readonly object _planGate=new object(),_audioGate=new object();
        private readonly DecodedAudioCache _audio=new DecodedAudioCache(8L*1024*1024);
        internal int Count=>_parts.Count;
        internal long DecodedBytes {get{lock(_audioGate)return _audio.Bytes;}}
        internal int PlanCount {get{lock(_planGate)return _plans.Count;}}
        internal static void Load(string root)
        {
            var bank=new CasComponentLibrary();string index=Path.Combine(root,"catalog.jsonl");
            if(File.Exists(index))
            {
                int count=0;
                foreach(string row in File.ReadLines(index))
                {
                    if(++count>4096)break;if(row.Length>8192)continue;
                    var fields = MiniJson.ParseObject(row);
                    if (fields == null) continue;
                    string key=MiniJson.ExtractString(fields,"key"),file=MiniJson.ExtractString(fields,"file"),text=MiniJson.ExtractString(fields,"text"),hash=MiniJson.ExtractString(fields,"sha256"),voice=MiniJson.ExtractString(fields,"voice"),contour=MiniJson.ExtractString(fields,"contour");
                    if(voice!="control01"||!Regex.IsMatch(key??"",@"^[a-z0-9_/-]{1,96}$")||string.IsNullOrWhiteSpace(text)||text.Length>512||
                       string.IsNullOrEmpty(file)||file!=Path.GetFileName(file)||!VorbisAudio.SupportedName(file)||
                       !Regex.IsMatch(hash??"",@"^[a-fA-F0-9]{64}$")||(contour!="sentence"&&contour!="continuation"))continue;
                    string path=Path.Combine(root,file);if(!File.Exists(path))continue;
                    bank._parts[key]=new Part{Key=key,Text=text,File=path,Hash=hash,Contour=contour};bank._phrases[text]=key;
                    if(key.StartsWith("location/",StringComparison.Ordinal))bank._locationAliases[LocationAlias(text)]=key;
                }
            }
            if (bank.Count > 0) bank.AddSplashParts(RecordedRadioLibrary.Current.Addresses);
            Current=bank;
        }
        internal bool Has(string key)=>Enabled&&_parts.ContainsKey(key);
        internal bool RegisterStandalone(string key,out string text){text=null;if(!Enabled||!_parts.TryGetValue(key,out var part))return false;if(!RegisterWithHeader(part.Text,new string[0],key,out var ignored))return false;text=part.Text;return true;}
        private static string SpokenLocation(string name) => Overwatch.Comms.InvernoAtc.LocationName(name);
        internal string RecoveryField(string name){
            if(!Enabled||string.IsNullOrWhiteSpace(name))return null;
            string wanted=BaseName("Nearest usable friendly airfield is "+SpokenLocation(name)+".");
            foreach(var p in _parts.Values)if(p.Key.StartsWith("recovery/field/",StringComparison.Ordinal)&&BaseName(p.Text)==wanted)return p.Key;
            return null;
        }
        internal string HomePlateField(string name){
            if(!Enabled||string.IsNullOrWhiteSpace(name))return null;
            string wanted=BaseName("Home plate is "+SpokenLocation(name)+".");
            foreach(var p in _parts.Values)if(p.Key.StartsWith("rtb/home-plate/",StringComparison.Ordinal)&&BaseName(p.Text)==wanted)return p.Key;
            return null;
        }
        private static string LocationAlias(string phrase)=>Overwatch.Comms.SpeechText.FoldForCompare(Overwatch.Comms.SpeechText.Normalize(phrase));
        internal string PhraseKey(string phrase){if(!Enabled||phrase==null)return null;if(_phrases.TryGetValue(phrase,out string key))return key;return _locationAliases.TryGetValue(LocationAlias(phrase),out key)?key:null;}
        internal string[] LocationKeys(string phrase){
            string whole=PhraseKey(phrase);if(whole!=null)return new[]{whole};
            // Keep the approved continuous reads where they exist. Other map
            // landmarks use the same actor's direction and exact name pieces.
            var match=Regex.Match(phrase??"",@"^Target area (inside|north of|northeast of|east of|southeast of|south of|southwest of|west of|northwest of) (.+)\.$",RegexOptions.IgnoreCase);
            if(!Enabled||!match.Success)return new string[0];
            string prefix="location-prefix/"+match.Groups[1].Value.ToLowerInvariant().Replace(" of","");
            string wanted=BaseName(SpokenLocation(match.Groups[2].Value));if(!Has(prefix))return new string[0];
            foreach(var p in _parts.Values)if((p.Key.StartsWith("alert/impact-location/",StringComparison.Ordinal)||p.Key.StartsWith("location-name/",StringComparison.Ordinal))&&BaseName(p.Text)==wanted)return new[]{prefix,p.Key};
            return new string[0];
        }
        private static string BaseName(string value)=>Regex.Replace((value??"").ToLowerInvariant(),@"[^a-z0-9]","").Replace("ninertwo","92").Replace("ninetwo","92");
        internal string AlertLocation(string name){if(!Enabled||string.IsNullOrWhiteSpace(name))return null;string wanted=BaseName("of "+SpokenLocation(name)+".");foreach(var p in _parts.Values)if(p.Key.StartsWith("alert/location/",StringComparison.Ordinal)&&BaseName(p.Text)==wanted)return p.Key;return null;}
        internal bool Register(string fullPrefix,IList<string> bodyKeys,out string body)
            =>RegisterWithHeader(fullPrefix,bodyKeys,PlayerHeader(fullPrefix),out body);
        private static string PlayerHeader(string prefix)
        {
            string player=(prefix??"").Split(',')[0];int slot=Overwatch.Comms.PlayerCallsignRoster.SlotFor(player);
            return slot>0?"header/falcon-1-"+slot:"header/unsupported-player";
        }
        internal bool RegisterBroadcast(string fullPrefix,IList<string> bodyKeys,bool vicinity,out string body)
            =>RegisterWithHeader(fullPrefix,bodyKeys,vicinity?"header/area-alert":"header/overwatch",out body);
        internal bool RegisterAreaAlert(string name,IList<string> bodyKeys,out string text){
            text=null;if(!Enabled||string.IsNullOrWhiteSpace(name))return false;
            string wanted=BaseName("Any units in the vicinity of "+SpokenLocation(name)+", Overwatch.");
            foreach(var p in _parts.Values)if(p.Key.StartsWith("alert/opening/",StringComparison.Ordinal)&&BaseName(p.Text)==wanted){string prefix=p.Text+" ";if(!RegisterWithHeader(prefix,bodyKeys,p.Key,out var body))return false;text=prefix+body;return true;}return false;
        }
        internal bool RegisterNuclearAlert(string name,IList<string> bodyKeys,out string text){
            text=null;if(!Enabled||string.IsNullOrWhiteSpace(name))return false;
            string wanted=BaseName("Any units in the vicinity of "+SpokenLocation(name)+", Overwatch. Immediate warning! Nuclear weapon inbound!");
            foreach(var p in _parts.Values)if(p.Key.StartsWith("alert/nuclear-opening/",StringComparison.Ordinal)&&BaseName(p.Text)==wanted){
                string prefix=bodyKeys!=null&&bodyKeys.Count>0?p.Text+" ":p.Text;
                if(!RegisterWithHeader(prefix,bodyKeys,p.Key,out var body))return false;text=prefix+body;return true;
            }return false;
        }
        internal bool RegisterMassLaunch(out string text){
            text=null;if(!_parts.TryGetValue("alert/nuclear-mass",out var p))return false;
            if(!RegisterWithHeader(p.Text,new string[0],p.Key,out var ignored))return false;text=p.Text;return true;
        }
        internal bool RegisterImpactLocations(IList<string> names,out string text){
            text=null;if(names==null||names.Count==0||names.Count>12||!_parts.TryGetValue("alert/impact-header",out var header))return false;
            var keys=new List<string>();foreach(string name in names){string key=null;foreach(var p in _parts.Values)if(p.Key.StartsWith("alert/impact-location/",StringComparison.Ordinal)&&BaseName(p.Text)==BaseName(SpokenLocation(name))){key=p.Key;break;}if(key==null)return false;keys.Add(key);}
            if(keys.Count>1){if(!Has("targets/and"))return false;keys.Insert(keys.Count-1,"targets/and");}
            if(!RegisterWithHeader(header.Text+" ",keys,header.Key,out var body))return false;text=header.Text+" "+body;return true;
        }
        private bool RegisterWithHeader(string fullPrefix,IList<string> bodyKeys,string headerKey,out string body)
        {
            body=null;if(!Enabled||bodyKeys==null||bodyKeys.Count>63||!_parts.TryGetValue(headerKey,out var header))return false;
            var parts=new Part[bodyKeys.Count+1];parts[0]=header;var words=new string[bodyKeys.Count];
            for(int i=0;i<bodyKeys.Count;i++){if(!_parts.TryGetValue(bodyKeys[i],out var p))return false;parts[i+1]=p;words[i]=p.Text;if(bodyKeys[i].StartsWith("alert/source/",StringComparison.Ordinal)&&i+1<bodyKeys.Count&&bodyKeys[i+1]=="track/prefix")words[i]=p.Text.TrimEnd('.')+",";}
            if(headerKey=="alert/impact-header")for(int i=0;i<bodyKeys.Count-1;i++)if(bodyKeys[i].StartsWith("alert/impact-location/",StringComparison.Ordinal))words[i]=words[i].TrimEnd('.')+(bodyKeys.Count==3?"":",");
            body=string.Join(" ",words);string text=fullPrefix+body;
            lock(_planGate)
            {
                if(_plans.ContainsKey(text))_order.Remove(text);_plans[text]=parts;_order.AddLast(text);
                while(_plans.Count>96){string old=_order.First.Value;_order.RemoveFirst();_plans.Remove(old);}
            }
            return true;
        }
        internal bool IsPrepared(string voice,string text)
        {if(!Enabled||voice!="control01")return false;lock(_planGate)return _plans.ContainsKey(text);}
        internal string[] ExportPlan(string text)
        {
            lock(_planGate){if(!Enabled||text==null||!_plans.TryGetValue(text,out var parts))return new string[0];
                var keys=new string[parts.Length];for(int i=0;i<keys.Length;i++)keys[i]=parts[i].Key;return keys;}
        }
        internal bool ImportPlan(string text,string[] keys)
        {
            if(keys==null||keys.Length==0)return true;
            if(!Enabled||string.IsNullOrWhiteSpace(text)||text.Length>2048||keys.Length>64)return false;
            var parts=new Part[keys.Length];
            for(int i=0;i<keys.Length;i++)if(keys[i]==null||!_parts.TryGetValue(keys[i],out parts[i]))return false;
            lock(_planGate){if(_plans.ContainsKey(text))_order.Remove(text);_plans[text]=parts;_order.AddLast(text);
                while(_plans.Count>96){string old=_order.First.Value;_order.RemoveFirst();_plans.Remove(old);}}
            return true;
        }
        private ClipData Read(Part part)
        {
            lock(_audioGate)if(_audio.TryGet(part.Key,64,out var hit))return hit;
            var clip = part.LocalClip != null ? part.LocalClip() : ReadCatalogClip(part);
            if(clip.SampleRate!=24000||clip.Samples==null||clip.Samples.Length<960||clip.Samples.Length>24000*20)throw new InvalidDataException("Invalid CAS component PCM");
            foreach(float sample in clip.Samples)if(float.IsNaN(sample)||float.IsInfinity(sample)||Math.Abs(sample)>1)throw new InvalidDataException("Invalid CAS sample");
            lock(_audioGate)_audio.Add(part.Key,clip,64);return clip;
        }
        private static ClipData ReadCatalogClip(Part part)
        {
            byte[] bytes=File.ReadAllBytes(part.File);if(bytes.Length>1024*1024)throw new InvalidDataException("CAS component too large");
            using(var hash=SHA256.Create())if(!string.Equals(BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-",""),part.Hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("CAS component checksum changed");
            return WavParser.Parse(bytes);
        }
        private static bool IsConjunction(Part part) => part.Key == "targets/and" || part.Key == "splash/and";

        internal bool TryRead(string voice,string text,out ClipData clip)
        {
            clip=null;if(!Enabled||voice!="control01")return false;Part[] parts;
            lock(_planGate)if(!_plans.TryGetValue(text,out parts))return false;
            try
            {
                var clips=new ClipData[parts.Length];var gaps=new int[parts.Length];int length=0;
                for(int i=0;i<parts.Length;i++)
                {
                    clips[i] = Read(parts[i]);
                    if (i > 0)
                    {
                        var previous = parts[i - 1];
                        double pause = previous.Key == "splash/track" ? .040
                            : previous.Contour == "sentence" ? .10
                            : IsConjunction(parts[i]) || IsConjunction(previous) ? .025 : .055;
                        gaps[i] = (int)(24000 * pause);
                    }
                    length+=clips[i].Samples.Length+gaps[i];if(length>24000*60)throw new InvalidDataException("CAS composition exceeds one minute");
                }
                var joined=new float[length];int offset=0;
                for(int i=0;i<clips.Length;i++){offset+=gaps[i];Array.Copy(clips[i].Samples,0,joined,offset,clips[i].Samples.Length);offset+=clips[i].Samples.Length;}
                clip=new ClipData{SampleRate=24000,Samples=joined,NativeRadioColor=true};
                Plugin.Log?.LogInfo("Recorded CAS: "+parts.Length+" clean components assembled; radio/cues applied once by playback.");return true;
            }
            catch(Exception error) when(error is IOException||error is UnauthorizedAccessException||error is InvalidDataException)
            {Plugin.Log?.LogWarning("Recorded CAS unavailable; using whole-transmission Overwatch fallback: "+error.Message);return false;}
        }
    }
}
