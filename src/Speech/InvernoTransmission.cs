using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Overwatch.Comms;

namespace Overwatch.Speech {
    // A single actor throughout. '@' inserts the checksum-verified, host-assigned
    // pilot address at the correct point (mid-sentence for clearance delivery).
    internal sealed class InvernoTransmission {
        internal const string Prefix = "Overwatch.Audio.Inverno.";
        readonly string[] parts;
        internal InvernoTransmission(string[] components) { parts = components; }

        internal ClipData Assemble(PlayerAddressBook addresses, RecordedRadioLine line) {
            var output = new List<float>();
            bool afterAssignment=false;
            foreach (string part in parts) {
                float[] samples;
                if (part == "@") {
                    samples = addresses.HeaderSamples(line.Voice, Math.Max(1,line.PlayerSlot));
                } else {
                    using (var stream = typeof(InvernoTransmission).Assembly.GetManifestResourceStream(Prefix+part+".wav")) {
                        if (stream == null || stream.Length > 1024*1024) throw new InvalidDataException("Missing ATC component");
                        using (var reader = new BinaryReader(stream)) {
                            var clip = WavParser.Parse(reader.ReadBytes((int)stream.Length));
                            if (clip.SampleRate!=24000 || clip.Samples==null || clip.Samples.Length<480)
                                throw new InvalidDataException("Invalid ATC component");
                            samples=clip.Samples;
                        }
                    }
                }
                if (output.Count > 0) output.AddRange(new float[afterAssignment ? 3240 : 720]);
                afterAssignment = part == "@" && output.Count > 0;
                output.AddRange(samples);
                if (output.Count > 24*24000) throw new InvalidDataException("Overlong ATC transmission");
            }
            return new ClipData{SampleRate=24000,NativeRadioColor=true,Samples=output.ToArray()};
        }
    }

    internal sealed partial class RecordedRadioLibrary {
        internal int InvernoCount {get;private set;}

        // Only the station-neutral instructions verified at build time may be shared.
        // Keep old map bindings intact even when voice, text and waveform are identical.
        void LoadInverno() {
            if (_addresses.HeaderCount==0) return;
            var assembly=typeof(InvernoTransmission).Assembly;
            var resources=new HashSet<string>(assembly.GetManifestResourceNames(),StringComparer.Ordinal);
            using(var stream=assembly.GetManifestResourceStream(InvernoTransmission.Prefix+"lines.tsv")) {
                if (stream==null) return;
                using(var reader=new StreamReader(stream))
                using(var hash=SHA256.Create()) {
                    string row;
                    while((row=reader.ReadLine())!=null) {
                        var f=row.Split('\t');
                        if (f.Length!=7 || !HasVoice(f[1]) || !_addresses.HasHeader(f[1],1)) continue;
                        var station=InvernoAtc.Find(TowerAirspacePolicy.BaseName(f[0]));
                        if (station==null) continue;
                        string id=f[1]+"\n"+f[2];
                        _groups.TryGetValue(id,out var group);
                        RecordedRadioLine line=null;
                        if(f[6].Length>0) {
                            if (group==null) continue;
                            foreach(var candidate in group) {
                                if (candidate.InvernoBinding==null && candidate.Sha256==f[6] &&
                                    candidate.Text==f[4] && (candidate.Runway??"")==f[3]) {
                                    line=candidate.Copy();
                                    break;
                                }
                            }
                            if(line==null)continue;
                        } else {
                            var parts=f[5].Split(' ');
                            if (parts.Length<2 || parts.Length>6 ||
                                Array.FindAll(parts,p=>p=="@").Length!=1 ||
                                Array.Exists(parts,p=>p!="@"&&!resources.Contains(InvernoTransmission.Prefix+p+".wav"))) continue;
                            line=new RecordedRadioLine {Voice=f[1],Key=f[2],Pilot="Falcon 1-1",Text=f[4],
                                Runway=f[3].Length==0?null:f[3],Inverno=new InvernoTransmission(parts)};
                        }
                        line.TowerStation=f[0];
                        line.InvernoBinding=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(row))).Replace("-","").ToLowerInvariant();
                        if (group==null) _groups[id]=group=new List<RecordedRadioLine>();
                        group.Add(line);
                        string take=line.Voice+"~take-"+line.Binding.Substring(0,16);
                        if(!_takes.TryGetValue(take,out var takes))_takes[take]=takes=new List<RecordedRadioLine>();
                        takes.Add(line);
                        InvernoCount++;
                        LoadedLines++;
                    }
                }
            }
        }
    }
}
