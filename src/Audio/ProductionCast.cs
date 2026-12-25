using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Overwatch.Comms;
using Overwatch.Game;
using Overwatch.Speech;
namespace Overwatch.Audio
{
    // Exact identities from the user's casting desk. No cloud synthesis in game.
    internal sealed class ProductionCast
    {
        internal static ProductionCast Current=new ProductionCast();
        private sealed class Assignment {internal string Callsign,Kind,Voice;internal bool RecordedOnly;}
        private readonly List<Assignment> _assignments=new List<Assignment>();
        private readonly Dictionary<string,Assignment> _byIdentity=new Dictionary<string,Assignment>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string,Assignment> _pilots=new Dictionary<string,Assignment>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<uint,string> _kind=new Dictionary<uint,string>();
        private readonly Dictionary<uint,string> _identity=new Dictionary<uint,string>();
        internal int Count=>_assignments.Count;
        internal string TowerStation;
        internal static void Load(string root)
        {
            var roster=new ProductionCast();string file=Path.Combine(root,"cast-assignments.jsonl");
            if(File.Exists(file))foreach(string row in File.ReadLines(file))
            {
                if(roster._assignments.Count>=4096||row.Length>2048)break;
                string callsign=MiniJson.ExtractString(row,"callsign"),kind=MiniJson.ExtractString(row,"kind"),voice=MiniJson.ExtractString(row,"voice");
                if(string.IsNullOrWhiteSpace(callsign)||callsign.Length>64||callsign.Contains("\n")||callsign.Contains("\r")||
                    !Regex.IsMatch(voice??"",@"^[a-z0-9_-]{1,96}$")||
                    (kind!="ground"&&kind!="air"&&kind!="helicopter"&&kind!="naval"&&kind!="tower"))continue;
                bool recordedOnly=MiniJson.ExtractString(row,"mode")=="recorded";
                // Recorded-only assignments require an available entry in the installed bank.
                if(recordedOnly ? !RecordedRadioLibrary.Current.HasVoice(voice) : !File.Exists(Path.Combine(root,"Profiles",voice+".safetensors")))continue;
                var assignment=new Assignment{Callsign=callsign.Trim(),Kind=kind,Voice=voice,RecordedOnly=recordedOnly};
                roster._assignments.Add(assignment);string identity=kind+"\n"+assignment.Callsign;
                if(!roster._byIdentity.ContainsKey(identity))roster._byIdentity.Add(identity,assignment);
                if((kind=="air"||kind=="helicopter")&&!roster._pilots.ContainsKey(assignment.Callsign))roster._pilots.Add(assignment.Callsign,assignment);
            }
            // Extend only an installed production roster, using its recorded actors.
            // An explicit owner assignment always takes priority.
            var towerVoices = new HashSet<string>(StringComparer.Ordinal);
            foreach(var actor in roster._assignments)if(actor.Kind=="tower")towerVoices.Add(actor.Voice);
            foreach(var station in InvernoAtc.All) {
                string identity="tower\n"+station.Name;
                if(!towerVoices.Contains(station.Voice)||roster._byIdentity.ContainsKey(identity))continue;
                var assignment=new Assignment{Callsign=station.Name,Kind="tower",Voice=station.Voice,RecordedOnly=true};
                roster._assignments.Add(assignment);
                roster._byIdentity.Add(identity,assignment);
            }
            Current=roster;
        }
        internal void Observe(Snapshot snapshot)
        {
            if(!snapshot.InMission){_kind.Clear();_identity.Clear();return;}
            if(!snapshot.HasUnitSnapshot)return;
            _kind.Clear();_identity.Clear();
            foreach(var unit in snapshot.UnitLifecycles)
            {
                if(!unit.IsFriendly||unit.Disabled||unit.IsPlayer||unit.Id==0)continue;
                string kind=Kind(unit);
                if(kind==null||CallsignRoster.Role(unit)=="excluded")continue;
                _kind[unit.Id]=kind;_identity[unit.Id]=FriendlyTacticalRegistry.Current.UnitCallsign(unit.Id);
            }
        }
        internal string Select(RadioRole role,RadioEventType type,string text,uint subjectId)
        {return SelectInternal(role,type,text,subjectId,false);}
        internal string SelectRecorded(RadioRole role,RadioEventType type,string text,uint subjectId)
        {return SelectInternal(role,type,text,subjectId,true);}
        internal string NavalVoice(string callsign){return callsign!=null&&_byIdentity.TryGetValue("naval\n"+callsign,out var a)?a.Voice:null;}
        internal string TowerVoice(string station){return station!=null&&_byIdentity.TryGetValue("tower\n"+station,out var a)?a.Voice:null;}
        internal string AssignedVoice(string kind,string callsign){
            if(callsign==null)return null;
            if(kind=="air"&&_pilots.TryGetValue(callsign,out var pilot))return pilot.Voice;
            return _byIdentity.TryGetValue(kind+"\n"+callsign,out var assigned)?assigned.Voice:null;
        }
        internal string CapturedPilotVoice(string callsign) {
            if(callsign!=null&&_pilots.TryGetValue(callsign,out var a))return VoicePoolPolicy.Prefix+a.Voice;
            return null;
        }
        internal static string Kind(UnitLifecycleInfo unit)
        {
            if(unit.IsShip)return "naval";
            if(!unit.IsAircraft)return unit.IsGroundVehicle?"ground":null;
            string role=CallsignRoster.Role(unit);
            switch(role)
            {
                case "excluded":return null;
                case "transport-helicopter":case "scout-helicopter":case "heavy-attack-helicopter":case "attack-helicopter":return "helicopter";
                case "heavy-vtol":case "light-coin":case "cavalier":case "compass":case "vagrant":case "strategic-bomber":case "supersonic-bomber":
                case "fleet-interceptor":case "interceptor":case "fighter":case "attack-aircraft":case "heavy-multirole":case "awacs":case "electronic-warfare":case "cargo":return "air";
                default:return unit.IsHelicopter?"helicopter":"air";
            }
        }
        private string SelectInternal(RadioRole role,RadioEventType type,string text,uint subjectId,bool allowRecordedOnly)
        {
            if(role==RadioRole.Tower)
            {
                // A named destination in a handoff is not the transmitting station.
                if(TowerStation!=null&&_byIdentity.TryGetValue("tower\n"+TowerStation,out var tuned))
                    return allowRecordedOnly||!tuned.RecordedOnly?VoicePoolPolicy.Prefix+tuned.Voice:null;
                foreach(var a in _assignments)if((allowRecordedOnly||!a.RecordedOnly)&&a.Kind=="tower"&&(string.Equals(TowerStation,a.Callsign,StringComparison.OrdinalIgnoreCase)||ContainsStation(text,a.Callsign)))return VoicePoolPolicy.Prefix+a.Voice;
                return null;
            }
            if(role!=RadioRole.Game)return null;
            if(VoicePoolPolicy.IsGround(type))
            {
                if(text!=null&&_byIdentity.TryGetValue("ground\n"+text.Trim(),out var exact)&&(allowRecordedOnly||!exact.RecordedOnly))return VoicePoolPolicy.Prefix+exact.Voice;
                // A named destination in a handoff is not the transmitting station.
                if(TowerStation!=null&&_byIdentity.TryGetValue("tower\n"+TowerStation,out var tuned))
                    return allowRecordedOnly||!tuned.RecordedOnly?VoicePoolPolicy.Prefix+tuned.Voice:null;
                foreach(var a in _assignments)if((allowRecordedOnly||!a.RecordedOnly)&&a.Kind=="ground"&&VoiceIntentParser.ContainsSpokenCallsign(text,a.Callsign))return VoicePoolPolicy.Prefix+a.Voice;
                return null;
            }
            if(!_kind.TryGetValue(subjectId,out string kind)||!_identity.TryGetValue(subjectId,out string callsign))return null;
            if(_byIdentity.TryGetValue(kind+"\n"+callsign,out var assigned)&&(allowRecordedOnly||!assigned.RecordedOnly))return VoicePoolPolicy.Prefix+assigned.Voice;
            foreach(var a in _assignments)if((allowRecordedOnly||!a.RecordedOnly)&&a.Kind==kind&&string.Equals(a.Callsign,callsign,StringComparison.OrdinalIgnoreCase))return VoicePoolPolicy.Prefix+a.Voice;
            return null;
        }
        private static bool ContainsStation(string text,string station)
        {return SpeechText.Normalize(text).Contains(SpeechText.Normalize(station));}
    }
}
