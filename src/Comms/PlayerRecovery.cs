using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using RadioChatter.Game;
using RadioChatter.Audio;
using RadioChatter.Speech;
using UnityEngine;

namespace RadioChatter.Comms {
 internal static class PlayerRecoveryPolicy {
  internal static bool Finite(GPos p)=>Finite(p.x)&&Finite(p.y)&&Finite(p.z);
  static bool Finite(float n)=>!float.IsNaN(n)&&!float.IsInfinity(n);
  internal static bool Usable(Snapshot s,AirbaseInfo b){
   if(b.IsCarrier||b.InstanceId==0||!Finite(b.Position)||b.Runways==null)return false;
   foreach(var control in s.BaseControls)if(control.Id==b.InstanceId&&(!control.Friendly||control.Disabled))return false;
   foreach(var r in b.Runways)if(r.Landing&&Finite(r.Start)&&Finite(r.End)&&GPos.Distance2D(r.Start,r.End)>10&&Finite(r.HeadingDeg))return true;
   return false;
  }
  internal static bool Nearest(Snapshot s,out AirbaseInfo home){
   home=default(AirbaseInfo);if(s==null||!s.InMission||!s.Player.Valid||s.Player.Destroyed||s.Player.Ejected||!Finite(s.Player.Position))return false;
   float best=float.PositiveInfinity;
   foreach(var b in s.FriendlyAirbases)if(Usable(s,b)){float d=GPos.Distance2D(s.Player.Position,b.Position);if(d<best){best=d;home=b;}}
   return !float.IsPositiveInfinity(best);
  }
  internal static bool Terminal(string text)=>Regex.IsMatch(SpeechText.Normalize(text),@"\b(ejecting|punching out|bailing out|going down|lost control)\b");
  internal static bool Cancel(string text){string n=SpeechText.Normalize(text);return !Regex.IsMatch(n,@"\b(do not|dont|don t|never) cancel\b")&&Regex.IsMatch(n,@"\b(cancel (?:my |the )?(?:mayday|emergency)|emergency (?:cancelled|canceled|over)|no longer (?:an )?emergency)\b");}
  internal static bool Query(string text)=>Regex.IsMatch(SpeechText.Normalize(text),@"\b(nearest (?:airport|airfield|base)|emergency (?:vectors|recovery)|vectors? (?:to |for )?(?:an? |the )?(?:airport|airfield|recovery)|recovery (?:field|airfield|status))\b");
  internal static bool RegisterVector(Snapshot s,AirbaseInfo home,string player,bool acknowledge,bool revised,out string text,bool emergency=true,string acknowledgement="recovery/mayday",string handoff="recovery/handoff",bool homePlate=false){
   text=null;var bank=CasComponentLibrary.Current;var keys=new List<string>();
   if(acknowledge)keys.Add(acknowledgement);if(revised)keys.Add("recovery/revised");
   // Availability is a game fact. Missing name audio must never turn an available
   // landing site into the no-airfield response. The generic fallback still uses
   // that real field's bearing/range and never grants a landing clearance.
   string field=!emergency&&homePlate?bank.HomePlateField(home.Name):null;
   if(field==null)field=bank.RecoveryField(home.Name);
   if(field==null&&bank.Has("recovery/unnamed-field"))field="recovery/unnamed-field";
   if(field==null)return false;keys.Add(field);
   int bearing=Mathf.RoundToInt(GPos.Bearing(s.Player.Position,home.Position))%360;
   keys.Add("bearing/"+bearing.ToString("000"));
   int range=Math.Max(1,Mathf.RoundToInt(GPos.Distance2D(s.Player.Position,home.Position)/(s.Units==UnitsSystem.Imperial?1852f:1000f)));
   string rangeKey="range/"+(s.Units==UnitsSystem.Imperial?"imperial":"metric")+"/"+range;
   if(bank.Has(rangeKey))keys.Add(rangeKey);else{keys.Add("report/range");foreach(char digit in range.ToString())keys.Add("digit/"+digit+"/continuing");keys.Add(s.Units==UnitsSystem.Imperial?"report/nautical-miles":"report/klicks");}
   keys.Add(emergency?handoff:"recovery/handoff-normal");
   string prefix=player+", Overwatch. ";if(!bank.Register(prefix,keys,out string body))return false;text=prefix+body;return true;
  }
 }
 internal sealed class PlayerRecoverySession {
  internal bool Active;internal int Aircraft,Mission,Field;internal string FieldName;
  internal float LastSpoken=float.NegativeInfinity,GroundSince=float.NaN;
  internal void Clear(){Active=false;Aircraft=Mission=Field=0;FieldName=null;GroundSince=float.NaN;LastSpoken=float.NegativeInfinity;}
  internal void Begin(Snapshot s){if(Aircraft!=s.Player.AircraftInstanceId||Mission!=s.MissionInstanceId)Clear();Active=true;Aircraft=s.Player.AircraftInstanceId;Mission=s.MissionInstanceId;}
  internal bool Same(Snapshot s)=>Active&&s!=null&&s.InMission&&s.Player.Valid&&Aircraft==s.Player.AircraftInstanceId&&Mission==s.MissionInstanceId&&!s.Player.Destroyed&&!s.Player.Ejected;
 }
 internal sealed partial class CommsDirector {
  readonly PlayerRecoverySession _playerRecovery=new PlayerRecoverySession();
  bool QueueExperienceParts(string[] keys,Snapshot s,int priority=90,Func<bool> condition=null){
   string prefix=_config.EffectivePlayerCallsign+", Overwatch. ";
   keys=(string[])keys.Clone();for(int i=0;i<keys.Length;i++)keys[i]=_dialogueVariation.Pick(keys[i],CasComponentLibrary.Current.Has);
   if(!CasComponentLibrary.Current.Register(prefix,keys,out var body))return false;
   return QueueExperienceText(prefix+body,s,priority,condition:condition);
  }
  bool QueueExperienceText(string text,Snapshot s,int priority,int field=0,Func<bool> condition=null){
   int aircraft=s.Player.AircraftInstanceId,mission=s.MissionInstanceId;
   GroundSpeechPlayback.Plan(0,text,new GroundSpeechReceipt{SilentOnDestroyed=true,Valid=()=>_experienceSnapshot!=null&&_experienceSnapshot.InMission&&_experienceSnapshot.Player.Valid&&_experienceSnapshot.Player.AircraftInstanceId==aircraft&&_experienceSnapshot.MissionInstanceId==mission&&!_experienceSnapshot.Player.Destroyed&&!_experienceSnapshot.Player.Ejected&&(condition==null||condition())&&(field==0||RecoveryFieldAvailable(_experienceSnapshot,field))});
   return QueueText(RadioRole.Awacs,RadioEventType.VoiceCommandResponse,text,s.Time,priority,8,0,false,duplicateWindowSeconds:3,bypassStartupHold:true,recordedVoice:PocketTtsClient.OverlordVoiceId);
  }
  Snapshot _experienceSnapshot;
  void RespondPlayerMayday(Snapshot s,string text){
   _experienceSnapshot=s;
   if(!s.InMission||!s.Player.Valid)return;
   RadioNetPanel.Addressed(VoiceStation.Awacs);
   _log.LogInfo("Player emergency: aircraft="+s.Player.AircraftInstanceId+"; transcript=\""+text+"\"");
   if(PlayerRecoveryPolicy.Terminal(text)||s.Player.Destroyed||s.Player.Ejected){_playerRecovery.Clear();QueueExperienceParts(new[]{"recovery/going-down"},s,98);return;}
   if(s.Player.Grounded){QueueExperienceParts(new[]{"recovery/ground"},s,98,()=>_experienceSnapshot!=null&&_experienceSnapshot.Player.Grounded);return;}
   _playerRecovery.Begin(s);SendRecoveryVector(s,true,false);
  }
  void SendRecoveryVector(Snapshot s,bool acknowledge,bool revised){
   if(!_playerRecovery.Same(s))return;
   if(s.Time-_playerRecovery.LastSpoken<5)return;
   bool queued=false;
   if(PlayerRecoveryPolicy.Nearest(s,out var home)){
    if(PlayerRecoveryPolicy.RegisterVector(s,home,_config.EffectivePlayerCallsign,acknowledge,revised,out var vector,true,_dialogueVariation.Pick("recovery/mayday",CasComponentLibrary.Current.Has),_dialogueVariation.Pick("recovery/handoff",CasComponentLibrary.Current.Has)))queued=QueueExperienceText(vector,s,98,home.InstanceId,()=>_playerRecovery.Same(_experienceSnapshot)&&_playerRecovery.Field==home.InstanceId);
    else{_log.LogWarning("Emergency recovery recording unavailable for a known usable field: "+home.Name+"; holding the false no-airfield response.");queued=QueueExperienceParts(new[]{"recovery/mayday","recovery/status"},s,98,()=>_playerRecovery.Same(_experienceSnapshot));}
    _playerRecovery.Field=home.InstanceId;_playerRecovery.FieldName=home.Name;
   }else{queued=QueueExperienceParts(acknowledge?new[]{"recovery/mayday","recovery/no-field"}:new[]{"recovery/no-field"},s,98,()=>_playerRecovery.Same(_experienceSnapshot));_playerRecovery.Field=0;_playerRecovery.FieldName=null;}
   if(queued)_playerRecovery.LastSpoken=s.Time;
   _log.LogInfo("Emergency recovery: field="+(_playerRecovery.FieldName??"unconfirmed")+"; queued="+queued+"; no landing clearance implied.");
  }
  void UpdatePlayerRecovery(Snapshot s){
   _experienceSnapshot=s;
   if(!_playerRecovery.Active)return;
   if(!_playerRecovery.Same(s)){_playerRecovery.Clear();return;}
   if(s.Player.Grounded){
    if(float.IsNaN(_playerRecovery.GroundSince))_playerRecovery.GroundSince=s.Time;
    if(s.Time-_playerRecovery.GroundSince>=3){_playerRecovery.Clear();QueueExperienceParts(new[]{"recovery/landed"},s,85,()=>_experienceSnapshot!=null&&_experienceSnapshot.Player.Grounded);}
    return;
   }
   _playerRecovery.GroundSince=float.NaN;
   bool available=false;foreach(var b in s.FriendlyAirbases)if(b.InstanceId==_playerRecovery.Field&&PlayerRecoveryPolicy.Usable(s,b)){available=true;break;}
   if(!available&&s.Time-_playerRecovery.LastSpoken>=5&&(_playerRecovery.Field!=0||PlayerRecoveryPolicy.Nearest(s,out var replacement)))SendRecoveryVector(s,false,_playerRecovery.Field!=0);
  }
  static bool RecoveryFieldAvailable(Snapshot s,int id){foreach(var b in s.FriendlyAirbases)if(b.InstanceId==id)return PlayerRecoveryPolicy.Usable(s,b);return false;}
  void ResetPlayerExperience(){_playerRecovery.Clear();_sortieHome.Clear();_experienceSnapshot=null;PlayerTaskFeedback.Clear();_clarifyCasUntil=_confirmCheckInUntil=0;}
 }
}
