using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Overwatch.Comms;

namespace Overwatch.Speech
{
    // Metadata is loaded with the bank. PCM edits and checksum checks run only
    // on the speech worker, before a modular transmission's continuous beds.
    internal sealed class PlayerAddressBook
    {
        internal sealed class Span { internal int Start,End; }
        sealed class Header { internal string File,Hash; }
        readonly Dictionary<string,Span[]> _spans=new Dictionary<string,Span[]>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,Header> _headers=new Dictionary<string,Header>(StringComparer.Ordinal);
        internal int HeaderCount=>_headers.Count;
        static readonly Regex Address=new Regex(@"\bFalcon\s+(?:one[- ]one|1[- ]1)\b",RegexOptions.IgnoreCase);
        internal static PlayerAddressBook Load(string root)
        {
            var book=new PlayerAddressBook();string path=Path.Combine(root,"player-addresses.jsonl");
            if(!File.Exists(path))return book;
            int rows=0;
            foreach(string row in File.ReadLines(path))
            {
                if(++rows>8192)break;if(row.Length>8192)continue;
                var fields = MiniJson.ParseObject(row);
                if (fields == null) continue;
                string kind=MiniJson.ExtractString(fields,"kind"),hash=MiniJson.ExtractString(fields,"sha256");
                if(!Regex.IsMatch(hash??"",@"^[a-fA-F0-9]{64}$"))continue;
                if(kind=="header")
                {
                    string voice=MiniJson.ExtractString(fields,"voice"),file=MiniJson.ExtractString(fields,"file");
                    if(!int.TryParse(MiniJson.ExtractString(fields,"slot"),out int slot)||slot<1||slot>64||string.IsNullOrEmpty(voice)||
                       string.IsNullOrEmpty(file)||file!=Path.GetFileName(file)||file.Contains("/")||file.Contains("\\")||!VorbisAudio.SupportedName(file))continue;
                    file=Path.Combine(root,file);if(File.Exists(file))book._headers[voice+"\n"+slot]=new Header{File=file,Hash=hash};
                }
                else if(kind=="spans")
                {
                    if(!int.TryParse(MiniJson.ExtractString(fields,"count"),out int count)||count<1||count>8)continue;
                    var spans=new Span[count];bool valid=true;int previous=0;
                    for(int i=0;i<count;i++)
                    {
                        if(!int.TryParse(MiniJson.ExtractString(fields,"start"+i),out int start)||!int.TryParse(MiniJson.ExtractString(fields,"end"+i),out int end)||start<previous||end<=start||end>240000){valid=false;break;}
                        spans[i]=new Span{Start=start,End=end};previous=end;
                    }
                    if(valid)book._spans[hash]=spans;
                }
            }
            return book;
        }
        bool Controller(RecordedRadioLine line) => line.Voice == "control01" ||
            line.Key.StartsWith("tower_", StringComparison.Ordinal) || line.Key.StartsWith("approach_", StringComparison.Ordinal) ||
            line.Key.StartsWith("carrier_", StringComparison.Ordinal) || line.Key.StartsWith("vtol_", StringComparison.Ordinal) ||
            ((line.Key == "radio_check" || line.Key == "say_again") && _headers.ContainsKey(line.Voice + "\n1"));
        internal RecordedRadioLine Adapt(RecordedRadioLine line,int slot)
        {
            if(slot<=1)return line;
            if(!Address.IsMatch(line.Text)){if(Overwatch.Comms.PlayerCallsignRoster.SlotFor(line.Pilot)==1){var copy=line.Copy();copy.Pilot=PlayerCallsignRoster.NameFor(slot);return copy;}return line;}
            if(PlayerCallsignRoster.NameFor(slot)==null)return null;
            if (line.Inverno!=null) {
                if(!HasHeader(line.Voice,slot))return null;
                var variant=line.Copy();
                variant.PlayerSlot=slot;
                variant.Pilot=PlayerCallsignRoster.NameFor(slot);
                variant.Text=Address.Replace(line.Text,"Falcon one-"+Number(slot),1);
                return variant;
            }
            string sha=line.Recipe==null?line.Sha256:line.Recipe.Hashes[0];
            // Queue speech may also name Falcon 1-1 as the OTHER aircraft.
            // Only the leading address belongs to the requesting player.
            bool queue=line.Key.StartsWith("tower_queue_",StringComparison.Ordinal);
            if(!_spans.TryGetValue(sha??"",out var spans)||spans.Length!=(queue?1:Address.Matches(line.Text).Count))return null;
            bool controller=Controller(line);if(controller&&!_headers.ContainsKey(line.Voice+"\n"+slot))return null;
            var adapted=line.Copy();adapted.PlayerSlot=slot;adapted.AddressSpans=spans;adapted.AddressReplace=controller;
            adapted.Pilot=string.IsNullOrEmpty(line.Pilot)?line.Pilot:PlayerCallsignRoster.NameFor(slot);
            adapted.Text=controller?(queue?Address.Replace(line.Text,"Falcon one-"+Number(slot),1):Address.Replace(line.Text,"Falcon one-"+Number(slot))):Address.Replace(line.Text,"");
            if(!controller)
            {
                adapted.Text=Regex.Replace(adapted.Text,@"^\s*[,!:;.]+\s*","");
                adapted.Text=Regex.Replace(adapted.Text,@"\s+([,!.?])","$1");
                adapted.Text=Regex.Replace(adapted.Text,@"([,;:])\s*([,;:])","$1");
                adapted.Text=Regex.Replace(adapted.Text,@"\s{2,}"," ").Trim();
            }
            return adapted;
        }
        internal static string Number(int n)
        {
            string[] small={"zero","one","two","three","four","five","six","seven","eight","nine","ten","eleven","twelve","thirteen","fourteen","fifteen","sixteen","seventeen","eighteen","nineteen"};
            if(n<20)return small[n];string[] tens={"","","twenty","thirty","forty","fifty","sixty"};return tens[n/10]+(n%10==0?"":"-"+small[n%10]);
        }
        internal bool HasHeader(string voice,int slot)=>_headers.ContainsKey(voice+"\n"+slot);
        internal float[] HeaderSamples(string voice,int slot)
        {
            if(!_headers.TryGetValue(voice+"\n"+slot,out var h))throw new InvalidDataException("Missing player address");
            byte[] bytes=File.ReadAllBytes(h.File);
            if(bytes.Length>1024*1024)throw new InvalidDataException("Player address too large");
            using(var sha=SHA256.Create())if(!string.Equals(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-",""),h.Hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Player address checksum changed");
            var clip=WavParser.Parse(bytes);
            if(clip.SampleRate!=24000||clip.Samples.Length<480||clip.Samples.Length>240000)throw new InvalidDataException("Invalid player address");
            return clip.Samples;
        }
        internal ClipData Apply(RecordedRadioLine line,ClipData input)
        {
            if(line.PlayerSlot<=1)return input;
            if(input.SampleRate!=24000||input.Samples==null)throw new InvalidDataException("Invalid player-address PCM");
            float[] header=null;
            if(line.AddressReplace)header=HeaderSamples(line.Voice,line.PlayerSlot);
            var result=new List<float>();int offset=0;
            foreach(var span in line.AddressSpans)
            {
                if(span.Start<offset||span.End>input.Samples.Length)throw new InvalidDataException("Player address outside recording");
                Append(result,input.Samples,offset,span.Start-offset);
                if(header!=null)Append(result,header,0,header.Length);
                else if(span.Start>0&&span.End<input.Samples.Length)result.AddRange(new float[600]);
                offset=span.End;
            }
            Append(result,input.Samples,offset,input.Samples.Length-offset);
            if(result.Count<480||result.Count>24000*60)throw new InvalidDataException("Invalid edited transmission");
            return new ClipData{Samples=result.ToArray(),SampleRate=24000,NativeRadioColor=true};
        }
        static void Append(List<float> target,float[] source,int start,int count)
        {
            int edge=Math.Min(96,count/2);
            for(int i=0;i<count;i++){float gain=edge==0?1:Math.Min(1f,Math.Min((float)i/edge,(float)(count-1-i)/edge));target.Add(source[start+i]*gain);}
        }
    }
}
