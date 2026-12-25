using System;
using System.Collections.Generic;
using Overwatch.Game;
using Overwatch.Speech;
namespace Overwatch.Comms {
 internal static class TowerProcedureCoverage {
  static readonly string[] Common={"tower_proc_inbound","tower_proc_continue","tower_proc_hold_position","tower_proc_vacate","tower_proc_vacated","tower_proc_handoff","tower_proc_goaround"};
  internal static bool Ready(AirbaseInfo home,string caller){
   if(home.IsCarrier||home.Runways==null||home.Runways.Length==0)return false;
   string voice=Overwatch.Audio.ProductionCast.Current.TowerVoice(home.Name);if(voice==null)return false;
   var slots=new Dictionary<string,string>{{"callsign",caller},{"tower_station",home.Name}};
   foreach(string key in Common)if(!RecordedRadioLibrary.Current.HasMatching(voice,key,slots))return false;
   bool usable=false;
   foreach(var runway in home.Runways){
    if(!runway.Takeoff&&!runway.Landing)continue;
    string designator=RadioText.RunwayReference(runway.Name);if(string.IsNullOrWhiteSpace(designator))return false;
    slots["runway"]=designator;usable=true;
    if(!RecordedRadioLibrary.Current.HasMatching(voice,"tower_proc_hold",slots)||
       runway.Takeoff&&!RecordedRadioLibrary.Current.HasMatching(voice,"tower_proc_takeoff",slots)||
       runway.Takeoff&&InvernoAtc.Find(home.Name)!=null&&!RecordedRadioLibrary.Current.HasMatching(voice,"tower_queue_lineup",slots)||
       runway.Landing&&!RecordedRadioLibrary.Current.HasMatching(voice,"tower_proc_land",slots))return false;
   }return usable;
  }
 }
 internal static class TowerVoiceStation {
  internal static bool Supports(AirbaseInfo b)=>Overwatch.Audio.ProductionCast.Current.Count==0||Overwatch.Audio.ProductionCast.Current.TowerVoice(b.IsCarrier?"Carrier Control":b.Name)!=null;
  internal static string Select(Snapshot snapshot,int activeProcedureBase){
   if(snapshot==null||!snapshot.Player.Valid)return null;
   if(activeProcedureBase!=0)foreach(var b in snapshot.FriendlyAirbases)if(b.InstanceId==activeProcedureBase&&Supports(b)&&GPos.Distance2D(snapshot.Player.Position,b.Position)<35000)return b.Name;
   string name=null;float best=35000;
   foreach(var b in snapshot.FriendlyAirbases){if(!Supports(b))continue;float d=GPos.Distance2D(snapshot.Player.Position,b.Position);if(d<best){best=d;name=b.Name;}}
   return name;
  }
 }
}
