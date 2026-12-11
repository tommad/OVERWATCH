using System;
using System.Linq;
using RadioChatter.Comms;
using RadioChatter.Game;

namespace RadioChatter.Audio {
 internal static class RadioCaptionIdentity {
  internal static string Station(string station){
   if(string.IsNullOrWhiteSpace(station))return null;
   if(station.StartsWith(TowerAirspacePolicy.Prefix,StringComparison.Ordinal))return TowerAirspacePolicy.ApproachName(TowerAirspacePolicy.BaseName(station));
   return TowerRadioNames.Spoken(station);
  }
  internal static string Tower(RadioEventType type,string text,string station=null){
   string opening=text??"";int end=opening.IndexOf('.');if(end>=0)opening=opening.Substring(0,end);if(opening.Length>200)opening=opening.Substring(0,200);
   if(type==RadioEventType.TowerSectorHandoff&&SpeechText.IndexOfWord(SpeechText.Normalize(opening),"contact")>=0&&!string.IsNullOrEmpty(station)){
    string name=TowerAirspacePolicy.BaseName(station),parent=TowerControlWorld.Layout.Find(name)?.Parent??TowerAirspacePolicy.Parent(name);
    return TowerAirspacePolicy.ApproachName(parent);
   }
   string explicitStation=TowerRadioNames.SpeakerInOpening(opening);
   return explicitStation??Station(station)??RadioNetPanel.TowerDisplay??"Tower";
  }
  internal static string Speaker(RadioRole role,RadioEventType type,string text,Snapshot world,uint subject=0,string hint=null,string station=null,string player="Falcon 1-1"){
   if(type==RadioEventType.CommandAuthorization||type==RadioEventType.CommandMission)return "Command";
   if(role==RadioRole.Tower){
    if(!string.IsNullOrWhiteSpace(hint))return hint.StartsWith(TowerAirspacePolicy.Prefix,StringComparison.Ordinal)?Station(hint):hint.EndsWith("Approach",StringComparison.OrdinalIgnoreCase)||hint.EndsWith("Tower",StringComparison.OrdinalIgnoreCase)||hint.EndsWith("Control",StringComparison.OrdinalIgnoreCase)?hint:Station(hint);
    return Tower(type,text,station)??"Tower";
   }
   if(!string.IsNullOrWhiteSpace(hint))return hint;
   if(role==RadioRole.Awacs)return "Overwatch";
   if(RadioRoles.IsPlayerRole(role))return "You / "+player;
   if(role==RadioRole.System)return "Radio";
   return RadioNetPanel.SpeakerName(role,text,world,subject);
  }
 }
}
