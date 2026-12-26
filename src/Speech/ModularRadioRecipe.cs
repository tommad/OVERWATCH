using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace Overwatch.Speech
{
    // Recipes contain only same-speaker clean components. No web requests,
    // Unity calls: assembly and optional pre-rendered cockpit stems stay on the voice worker.
    internal sealed class ModularRadioRecipe
    {
        internal string[] Files, Hashes;internal string BindingHash;
        private int BedMinimumSamples;private string BedFile,BedHash,JoinFile,JoinHash;
        private static bool Asset(string root,JObject fields,string prefix,out string file,out string hash,Func<string,bool> exists){
            file=MiniJson.ExtractString(fields,prefix+"_file");hash=MiniJson.ExtractString(fields,prefix+"_sha256");
            if(file==null&&hash==null)return true;
            if(string.IsNullOrEmpty(file)||file!=Path.GetFileName(file)||file.Contains("\\")||file.Contains("/")||!VorbisAudio.SupportedName(file)||!Regex.IsMatch(hash??"",@"^[a-fA-F0-9]{64}$"))return false;
            file=Path.Combine(root,file);return exists(file);
        }
        private static readonly object Gate=new object();
        private static readonly DecodedAudioCache Cache=new DecodedAudioCache(8L*1024*1024);
        internal static long DecodedBytes {get{lock(Gate)return Cache.Bytes;}}
        internal static bool TryLoad(string root,string row,out ModularRadioRecipe recipe,Func<string,bool> exists=null)
            => TryLoad(root, row, MiniJson.ParseObject(row), out recipe, exists);

        internal static bool TryLoad(string root, string row, JObject fields,
                                    out ModularRadioRecipe recipe, Func<string,bool> exists=null)
        {
            exists=exists??File.Exists;
            recipe=null;string raw=MiniJson.ExtractString(fields,"part_count");
            if(raw==null)return true;
            if(!int.TryParse(raw,out int count)||count<2||count>6)return false;
            var value=new ModularRadioRecipe{Files=new string[count],Hashes=new string[count]};
            for(int i=0;i<count;i++)
            {
                string file=MiniJson.ExtractString(fields,"part"+i+"_file"),hash=MiniJson.ExtractString(fields,"part"+i+"_sha256");
                if(string.IsNullOrEmpty(file)||file!=Path.GetFileName(file)||file.Contains("\\")||file.Contains("/")||
                   !VorbisAudio.SupportedName(file)||!Regex.IsMatch(hash??"",@"^[a-fA-F0-9]{64}$"))return false;
                value.Files[i]=Path.Combine(root,file);value.Hashes[i]=hash;
                if(!exists(value.Files[i]))return false;
            }
            if(!Asset(root,fields,"bed",out value.BedFile,out value.BedHash,exists)||!Asset(root,fields,"join",out value.JoinFile,out value.JoinHash,exists))return false;
            string min=MiniJson.ExtractString(fields,"bed_min_ms");if(min!=null){if(!int.TryParse(min,out int milliseconds)||milliseconds<0||milliseconds>10000||value.BedFile==null)return false;value.BedMinimumSamples=milliseconds*24;}
            using(var hash=SHA256.Create())value.BindingHash=BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(row))).Replace("-","").ToLowerInvariant();
            recipe=value;return true;
        }
        private ClipData Read(int index)
            =>Read(Files[index],Hashes[index]);
        private ClipData Read(string file,string hash)
        {
            string key=file+"\n"+hash;
            lock(Gate)if(Cache.TryGet(key,96,out var hit))return hit;
            if(new FileInfo(file).Length>1024*1024)throw new InvalidDataException("Modular component too large");
            byte[] bytes=File.ReadAllBytes(file);
            using(var sha=SHA256.Create())if(!string.Equals(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-",""),hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Modular component checksum changed");
            var clip=WavParser.Parse(bytes);
            if(clip.SampleRate!=24000||clip.Samples==null||clip.Samples.Length<480||clip.Samples.Length>24000*20)throw new InvalidDataException("Invalid modular PCM");
            foreach(float x in clip.Samples)if(float.IsNaN(x)||float.IsInfinity(x)||Math.Abs(x)>1)throw new InvalidDataException("Invalid modular sample");
            lock(Gate)Cache.Add(key,clip,96);return clip;
        }
        internal ClipData Assemble(Func<ClipData,ClipData> firstPart=null)
        {
            var join=JoinFile==null?null:Read(JoinFile,JoinHash);int gap=join==null?1320:join.Samples.Length;
            var clips=new ClipData[Files.Length];int length=gap*(clips.Length-1);
            for(int i=0;i<clips.Length;i++){clips[i]=Read(i);if(i==0&&firstPart!=null)clips[i]=firstPart(clips[i]);length+=clips[i].Samples.Length;if(length>24000*60)throw new InvalidDataException("Modular transmission too long");}
            length=Math.Max(length,BedMinimumSamples);
            var samples=new float[length];int offset=0;
            for(int i=0;i<clips.Length;i++){if(i>0){if(join!=null)Array.Copy(join.Samples,0,samples,offset,gap);offset+=gap;}Array.Copy(clips[i].Samples,0,samples,offset,clips[i].Samples.Length);offset+=clips[i].Samples.Length;}
            if(BedFile!=null){var bed=Read(BedFile,BedHash);if(bed.Samples.Length<length)throw new InvalidDataException("Cockpit bed shorter than transmission");int fade=Math.Min(1440,length/2);for(int i=0;i<length;i++){float envelope=Math.Min(1f,Math.Min((float)i/fade,(float)(length-1-i)/fade));samples[i]+=bed.Samples[i]*envelope;}}
            if(BedFile!=null||join!=null){float peak=0;foreach(float sample in samples)peak=Math.Max(peak,Math.Abs(sample));if(peak>.96f){float gain=.96f/peak;for(int i=0;i<length;i++)samples[i]*=gain;}}
            return new ClipData{SampleRate=24000,Samples=samples,NativeRadioColor=true};
        }
    }
}
