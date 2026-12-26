using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace Overwatch.Speech
{
    internal sealed class RecordedRadioLine
    {
        internal ModularRadioRecipe Recipe;
        internal InvernoTransmission Inverno;
        internal string InvernoBinding;
        internal string Binding => InvernoBinding ?? (Recipe == null ? Sha256 : Recipe.BindingHash);
        internal int PlayerSlot; internal PlayerAddressBook.Span[] AddressSpans; internal bool AddressReplace;
        internal int LawnmowerMusicOffsetMs=-1;
        internal float Seconds;
        internal RecordedRadioLine Copy()=>(RecordedRadioLine)MemberwiseClone();
        internal string Voice, Key, Text, File, Sha256, Pilot, Station, Ground, Aircraft, Location, Delivery, Phase, NeedsLoss, Status, Regroup, Survivors, Losses, Runway, TowerStation, PlayerKill;
    }
    internal sealed partial class RecordedRadioLibrary
    {
        internal int LoadedLines {get;private set;}
        internal int StartupAssetChecks {get;private set;}
        internal static RecordedRadioLibrary Current = new RecordedRadioLibrary();
        private readonly Dictionary<string,List<RecordedRadioLine>> _groups = new Dictionary<string,List<RecordedRadioLine>>(StringComparer.Ordinal);
        private readonly HashSet<string> _voices=new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string,RecordedRadioLine> _exact = new Dictionary<string,RecordedRadioLine>(StringComparer.Ordinal);
        private readonly Dictionary<string,List<RecordedRadioLine>> _takes = new Dictionary<string,List<RecordedRadioLine>>(StringComparer.Ordinal);
        private readonly Dictionary<string,RecordedRadioLine> _selected = new Dictionary<string,RecordedRadioLine>(StringComparer.Ordinal);
        private readonly Queue<string> _selectedOrder=new Queue<string>();
        private readonly Dictionary<string,Queue<string>> _recent = new Dictionary<string,Queue<string>>(StringComparer.Ordinal);
        private PlayerAddressBook _addresses;
        internal PlayerAddressBook Addresses => _addresses;
        private readonly Random _random = new Random();
        private readonly object _gate = new object();
        internal int Count => _exact.Count;
        internal int AddressHeaderCount=>_addresses?.HeaderCount??0;
        internal static void Load(string root)
        {
            var library = new RecordedRadioLibrary();library._addresses=PlayerAddressBook.Load(root);
            var assets=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
            Func<string,bool> exists=path=>{if(assets.TryGetValue(path,out bool present))return present;present=File.Exists(path);assets[path]=present;library.StartupAssetChecks++;return present;};
            string catalog = Path.Combine(root,"catalog.jsonl");
            if (File.Exists(catalog))
            {
                int count=0;
                foreach(string row in File.ReadLines(catalog))
                {
                    if (++count>262144) break;
                    if (row.Length>8192) continue;
                    var fields = MiniJson.ParseObject(row);
                    if (fields == null) continue;
                    string file=MiniJson.ExtractString(fields,"file");
                    if (string.IsNullOrEmpty(file) || file!=Path.GetFileName(file) || !VorbisAudio.SupportedName(file)) continue;
                    var line=new RecordedRadioLine {
                        Voice=MiniJson.ExtractString(fields,"voice"), Key=MiniJson.ExtractString(fields,"key"), Text=MiniJson.ExtractString(fields,"text"),
                        File=Path.Combine(root,file), Sha256=MiniJson.ExtractString(fields,"sha256"), Pilot=MiniJson.ExtractString(fields,"pilot"),
                        Station=MiniJson.ExtractString(fields,"station"), Ground=MiniJson.ExtractString(fields,"ground"), Aircraft=MiniJson.ExtractString(fields,"aircraft"), Location=MiniJson.ExtractString(fields,"location"), Delivery=MiniJson.ExtractString(fields,"delivery"), Phase=MiniJson.ExtractString(fields,"phase"), NeedsLoss=MiniJson.ExtractString(fields,"needs_loss"), Status=MiniJson.ExtractString(fields,"status"), Regroup=MiniJson.ExtractString(fields,"regroup"), Survivors=MiniJson.ExtractString(fields,"survivors"), Losses=MiniJson.ExtractString(fields,"losses"), Runway=MiniJson.ExtractString(fields,"runway"), TowerStation=MiniJson.ExtractString(fields,"tower_station"), PlayerKill=MiniJson.ExtractString(fields,"player_kill") };
                    if (string.IsNullOrWhiteSpace(line.Voice)||string.IsNullOrWhiteSpace(line.Key)||string.IsNullOrWhiteSpace(line.Text)||!exists(line.File)) continue;
                    if(line.Voice.StartsWith("easter_",StringComparison.Ordinal)||line.Key=="tower_nuclear_panic"){
                        var duration=System.Text.RegularExpressions.Regex.Match(row,"\"seconds\"\\s*:\\s*([0-9]+(?:\\.[0-9]+)?)");
                        if(duration.Success&&float.TryParse(duration.Groups[1].Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out float seconds)&&seconds>0&&seconds<=300)line.Seconds=seconds;
                    }
                    // Early local-synth recovery clips predate the approved recorded cast.
                    // Do not resurrect their robotic voices when a live service is offline.
                    if(line.Key=="recovery_hold"&&MiniJson.ExtractString(fields,"approved_hold")!="true")continue;
                    if(!ModularRadioRecipe.TryLoad(root,row,fields,out line.Recipe,exists))continue;
                    if(line.Recipe!=null&&!System.Text.RegularExpressions.Regex.IsMatch(line.Sha256??"",@"^[a-fA-F0-9]{64}$"))continue;
                    if(line.Key=="support_kill_reaction"&&(string.IsNullOrWhiteSpace(line.Ground)||line.PlayerKill!="true"))continue;
                    if((line.Key=="tower_takeoff"||line.Key=="tower_final")&&
                        (string.IsNullOrWhiteSpace(line.Pilot)||string.IsNullOrWhiteSpace(line.Runway)))continue;
                    if(line.Key.StartsWith("support_coordination_",StringComparison.Ordinal)&&
                        (line.Voice!="control01"||line.Station!="Overwatch"||string.IsNullOrWhiteSpace(line.Ground)||line.Delivery!="composed"||
                        (line.Key!="support_coordination_initial"&&line.Key!="support_coordination_repeat")))continue;
                    if(line.Key.StartsWith("lost_contact_",StringComparison.Ordinal)&&
                        (line.Voice!="control01"||line.Station!="Overwatch"||string.IsNullOrWhiteSpace(line.Ground)||line.Delivery!="composed"||
                        (line.Key!="lost_contact_status"&&line.Key!="lost_contact_0"&&line.Key!="lost_contact_1"&&line.Key!="lost_contact_2"&&line.Key!="lost_contact_3")))continue;
                    if(line.Key=="post_status_request"||line.Key=="post_status_report"||line.Key=="post_status_ack")
                    {
                        // Status speech is never a wildcard completion: its factual branch,
                        // speaker, delivery and any named regroup recipient must be explicit.
                        if(string.IsNullOrEmpty(line.Ground)||line.Station!="Overwatch"||string.IsNullOrEmpty(line.Delivery)||
                            string.IsNullOrEmpty(line.Regroup)||!StatusCategory(line.Status))continue;
                        if(line.Status.EndsWith("_regroup",StringComparison.Ordinal)&&line.Regroup=="none")continue;
                        if(line.Key!="post_status_report"&&line.Delivery!="composed")continue;
                    }
                    string key=line.Voice+"\n"+line.Key;
                    if (!library._groups.TryGetValue(key,out var group)) library._groups[key]=group=new List<RecordedRadioLine>();
                    group.Add(line);
                    string binding=line.Recipe==null?line.Sha256:line.Recipe.BindingHash;
                    if(System.Text.RegularExpressions.Regex.IsMatch(binding??"",@"^[a-fA-F0-9]{64}$")){
                        string take=line.Voice+"~take-"+binding.Substring(0,16);
                        if(!library._takes.TryGetValue(take,out var takes))library._takes[take]=takes=new List<RecordedRadioLine>();
                        takes.Add(line);
                    }
                    library.LoadedLines++;
                    library._voices.Add(line.Voice);
                    // Same spoken words can have a context-specific alarm mix.
                    // Do not overwrite the generic defensive clip with that mix.
                    if(line.Key!="air_defensive_missile")library._exact[line.Voice+"\n"+line.Text]=line;
                }
            }
            library.LoadInverno();
            library.LoadTowerImpactCues();
            Current=library;
        }
        // The shared impact recording is nonverbal. Give each field a matching
        // caption and remote lookup without duplicating the sound on disk.
        private void LoadTowerImpactCues()
        {
            if (!_groups.TryGetValue("tower-incident-maris\nimpact", out var effects)) return;
            foreach (var effect in effects)
            {
                if (effect.Binding == null || effect.Binding.Length < 16) continue;
                if (!_takes.TryGetValue(effect.Voice+"~take-"+effect.Binding.Substring(0,16), out var takes)) continue;
                foreach (var field in Comms.TowerRadioNames.Stations)
                foreach (bool lost in new[]{true,false})
                {
                    var line = effect.Copy();
                    line.TowerStation = field;
                    line.Key = lost ? "tower_lost" : "tower_hit";
                    line.Text = "[" + Comms.TowerRadioNames.Spoken(field) +
                        (lost ? " transmission lost]" : " signal interrupted by impact]");
                    string key = line.Voice + "\n" + line.Key;
                    if (!_groups.TryGetValue(key, out var group)) _groups[key] = group = new List<RecordedRadioLine>();
                    group.Add(line);
                    takes.Add(line);
                }
            }
        }
        internal bool Has(string voice,string key) => _groups.ContainsKey(voice+"\n"+key);
        internal bool HasVoice(string voice)
        {
            return voice!=null&&_voices.Contains(voice);
        }
        private static bool StatusCategory(string value)=>value=="ready"||value=="losses"||value=="heavy"||value=="heavy_regroup"||value=="ineffective"||value=="ineffective_regroup";
        private static bool Eligible(RecordedRadioLine line,IDictionary<string,string> slots) =>
            Matches(line.Pilot,slots,"callsign")&&Matches(line.Station,slots,"awacs")&&Matches(line.Ground,slots,"ground_callsign")&&Matches(line.Aircraft,slots,"type")&&Matches(line.Location,slots,"recorded_location")&&Matches(line.Delivery,slots,"recorded_delivery")&&Matches(line.Phase,slots,"recorded_phase")&&Matches(line.NeedsLoss,slots,"recorded_new_loss")&&Matches(line.Status,slots,"recorded_status")&&Matches(line.Regroup,slots,"regroup_callsign")&&Matches(line.Survivors,slots,"survivors")&&Matches(line.Losses,slots,"losses")&&Matches(line.Runway,slots,"runway")&&Matches(line.TowerStation,slots,"tower_station")&&Matches(line.PlayerKill,slots,"recorded_player_kill");
        internal bool HasMatching(string voice,string key,IDictionary<string,string> slots)
        {
            if(!_groups.TryGetValue(voice+"\n"+key,out var group))return false;
            foreach(var source in group){var line=Adapt(source,slots);if(line!=null&&Eligible(line,slots))return true;}
            return false;
        }
        private static bool Matches(string expected,IDictionary<string,string> slots,string slot)
        { return string.IsNullOrEmpty(expected) || slots!=null && slots.TryGetValue(slot,out string value) && string.Equals(expected.Trim(),value.Trim(),StringComparison.OrdinalIgnoreCase); }
        internal bool TryPick(string voice,string key,IDictionary<string,string> slots,out RecordedRadioLine selected)
        {return TryPickFresh(voice,key,slots,null,out selected);}
        internal bool TryPickOriginalHandoff(string voice,IDictionary<string,string> slots,out RecordedRadioLine selected)
        {
            selected=null;if(!_groups.TryGetValue(voice+"\nsupport_handoff",out var group))return false;
            foreach(var source in group){var line=Adapt(source,slots);
                if(line!=null&&Eligible(line,slots)&&line.Text.Contains("is inbound to support.")&&line.Text.Contains("They'll pass the threat and location.")){selected=line;return true;}}
            return false;
        }
        internal bool TryPickFresh(string voice,string key,IDictionary<string,string> slots,Predicate<RecordedRadioLine> fresh,out RecordedRadioLine selected)
        {
            selected=null;
            if (!_groups.TryGetValue(voice+"\n"+key,out var group)) return false;
            var eligible=new List<RecordedRadioLine>();
            foreach(var source in group){var line=Adapt(source,slots);
                if (line!=null&&Eligible(line,slots)) eligible.Add(line);}
            if (eligible.Count==0) return false;
            // Prefer the exact caller/context take over a generic fallback in the same bank.
            int best=0;foreach(var line in eligible)best=Math.Max(best,Specificity(line));
            eligible.RemoveAll(line=>Specificity(line)<best);
            if(fresh!=null)eligible.RemoveAll(line=>!fresh(line));
            if(eligible.Count==0)return false;
            lock(_gate)
            {
                // Different factual branches have independent variation pools. A
                // singleton first call must not clear the follow-up history.
                string historyKey=voice+"\n"+key+"\n"+(eligible[0].Ground??"")+"\n"+Slot(slots,"recorded_delivery")+"\n"+Slot(slots,"recorded_phase");
                if(!_recent.TryGetValue(historyKey,out var recent))_recent[historyKey]=recent=new Queue<string>();
                int keep=Math.Min(4,eligible.Count-1);
                while(recent.Count>keep)recent.Dequeue();
                var available=new List<RecordedRadioLine>();
                foreach(var line in eligible)if(!recent.Contains(line.File))available.Add(line);
                if(available.Count==0){recent.Clear();available=eligible;}
                selected=available[_random.Next(available.Count)];recent.Enqueue(selected.File);
            }
            return true;
        }
        private RecordedRadioLine Adapt(RecordedRadioLine line,IDictionary<string,string> slots){
            if(!Matches(line.TowerStation,slots,"tower_station"))return null;
            int slot=Overwatch.Comms.PlayerCallsignRoster.SlotFor(Slot(slots,"callsign"));return _addresses.Adapt(line,slot);
        }
        internal string BindSelected(RecordedRadioLine line,int lawnmowerMusicOffsetMs=-1) {
            if(lawnmowerMusicOffsetMs>=0&&line.Voice=="easter_lawnmower"){line=line.Copy();line.LawnmowerMusicOffsetMs=Math.Min(86400000,lawnmowerMusicOffsetMs);}
            string alias=line.Voice+"~take-"+line.Binding.Substring(0,16)+(line.PlayerSlot>1?"~player-"+line.PlayerSlot:"")+(line.LawnmowerMusicOffsetMs>=0?"~lawn-radio-"+line.LawnmowerMusicOffsetMs:""),key=alias+"\n"+line.Text;
            lock(_gate){if(!_selected.ContainsKey(key)){_selected[key]=line;_selectedOrder.Enqueue(key);while(_selected.Count>64)_selected.Remove(_selectedOrder.Dequeue());}}
            return alias;
        }
        private bool TryResolve(string voice,string text,out RecordedRadioLine line){
            string key=voice+"\n"+text;if(_exact.TryGetValue(key,out line))return true;
            lock(_gate)if(_selected.TryGetValue(key,out line))return true;
            int slot=0,music=-1;string sourceVoice=voice;
            if(voice!=null&&voice.Contains("~lawn-radio-")){var tag=System.Text.RegularExpressions.Regex.Match(voice,@"^(easter_lawnmower~take-[a-fA-F0-9]{16})~lawn-radio-([0-9]{1,8})$");if(!tag.Success||!int.TryParse(tag.Groups[2].Value,out music)||music>86400000){line=null;return false;}sourceVoice=tag.Groups[1].Value;}
            if(sourceVoice!=null){var match=System.Text.RegularExpressions.Regex.Match(sourceVoice,@"^(.*)~player-([0-9]+)$");if(match.Success){sourceVoice=match.Groups[1].Value;if(!int.TryParse(match.Groups[2].Value,out slot)||slot<2||slot>64){line=null;return false;}}}
            if(sourceVoice!=null&&_takes.TryGetValue(sourceVoice,out var takes))foreach(var source in takes){var candidate=slot>1?_addresses.Adapt(source,slot):source;if(candidate!=null&&candidate.Text==text){line=candidate;if(music>=0){line=line.Copy();line.LawnmowerMusicOffsetMs=music;}return true;}}
            line=null;return false;
        }
        internal bool IsPrepared(string voice,string text) {return TryResolve(voice,text,out _);}
        internal string StationFor(string voice,string text){return TryResolve(voice,text,out var line)?line.TowerStation:null;}
        private static string Slot(IDictionary<string,string> slots,string key)
        {return slots!=null&&slots.TryGetValue(key,out string value)?(value??"").Trim().ToLowerInvariant():"";}
        private static int Specificity(RecordedRadioLine line)
        {
            // This runs for every eligible variation. Count fields directly instead
            // of allocating a temporary array for every candidate on every call.
            int n=0;
            if(!string.IsNullOrEmpty(line.Pilot))n++;if(!string.IsNullOrEmpty(line.Station))n++;
            if(!string.IsNullOrEmpty(line.Ground))n++;if(!string.IsNullOrEmpty(line.Aircraft))n++;
            if(!string.IsNullOrEmpty(line.Location))n++;if(!string.IsNullOrEmpty(line.Delivery))n++;
            if(!string.IsNullOrEmpty(line.Phase))n++;if(!string.IsNullOrEmpty(line.NeedsLoss))n++;
            if(!string.IsNullOrEmpty(line.Status))n++;if(!string.IsNullOrEmpty(line.Regroup))n++;
            if(!string.IsNullOrEmpty(line.Survivors))n++;if(!string.IsNullOrEmpty(line.Losses))n++;
            if(!string.IsNullOrEmpty(line.Runway))n++;if(!string.IsNullOrEmpty(line.TowerStation))n++;
            if(!string.IsNullOrEmpty(line.PlayerKill))n++;
            // Phase is a hard eligibility guard, not a preference over otherwise
            // compatible support wording. Keep both in the variation pool.
            if(line.Key.StartsWith("support_pack_",StringComparison.Ordinal)&&!string.IsNullOrEmpty(line.Phase))n--;
            return n;
        }
        // Only called from a voice worker. No disk decoding or hashing in the frame loop.
        internal bool TryRead(string voice,string text,out ClipData clip)
        {
            clip=null;
            if(!TryResolve(voice,text,out var line))return false;
            try
            {
                if(line.Inverno!=null){clip=line.Inverno.Assemble(_addresses,line);return true;}
                if(line.Recipe!=null){clip=line.Recipe.Assemble(line.PlayerSlot>1?(Func<ClipData,ClipData>)(part=>_addresses.Apply(line,part)):null);SetCombatDelivery(line,clip);return true;}
                byte[] bytes=File.ReadAllBytes(line.File);
                if(bytes.Length>8*1024*1024)return false;
                if(!string.IsNullOrEmpty(line.Sha256))using(var hash=SHA256.Create())
                    if(!string.Equals(BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", ""),line.Sha256,StringComparison.OrdinalIgnoreCase))return false;
                clip=WavParser.Parse(bytes);clip=_addresses.Apply(line,clip);clip.NativeRadioColor=true;clip.EasterMusic=line.Voice=="easter_papi";clip.LawnmowerMusicOffsetMs=line.LawnmowerMusicOffsetMs;SetCombatDelivery(line,clip);return true;
            }
            catch(InvalidDataException){return false;}
            catch(IOException){return false;}
            catch(UnauthorizedAccessException){return false;}
        }
        private static void SetCombatDelivery(RecordedRadioLine line,ClipData clip)
        {
            if(line.Key=="tac_combat_ground"||line.Key=="tac_combat_helicopter")clip.GroundCombatLevel=line.Delivery=="desperate"?1f:line.Delivery=="urgent"?.6f:0f;
        }
    }
}
