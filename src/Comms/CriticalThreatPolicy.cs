using System;using RadioChatter.Game;
namespace RadioChatter.Comms {
 internal static class CriticalThreatPolicy {
  internal static AirbaseInfo? TargetBase(Snapshot s,RadioEvent evt){
   if(s==null||float.IsNaN(evt.Position.x)||float.IsNaN(evt.Position.z)||float.IsInfinity(evt.Position.x)||float.IsInfinity(evt.Position.z))return null;
   if(evt.SubjectId!=0){bool known=false;foreach(var u in s.UnitLifecycles)if(u.Id==evt.SubjectId){if(!u.IsBuilding||!u.IsFriendly||u.Disabled)return null;known=true;break;}if(!known)return null;}
   AirbaseInfo? chosen=null;float closest=float.PositiveInfinity;
   foreach(var b in s.FriendlyAirbases){if(b.IsCarrier||string.IsNullOrWhiteSpace(b.Name))continue;float distance=GPos.Distance2D(evt.Position,b.Position);float radius=float.IsNaN(b.RadiusM)||float.IsInfinity(b.RadiusM)?250:Math.Max(250,Math.Min(2500,b.RadiusM));if(distance<=radius&&distance<closest){closest=distance;chosen=b;}}
   return chosen;
  }
  static readonly string[,] AircraftNames=new string[,] {
   {"Chicane","SAH-46","AttackHelo1"},
   {"Brawler","A-19","CAS1"},
   {"Cricket","CI-22","COIN"},
   {"Darkreach","SFB-81","Darkreach"},
   {"Medusa","EW-25","EW1"},
   {"Alkyon","AB-4","FastBomber1"},
   {"Revoker","FS-12","Fighter1"},
   {"Ifrit","KR-67","Multirole1"},
   {"Tarantula","VL-49","QuadVTOL1"},
   {"Vortex","FS-20","SmallFighter1"},
   {"Ibis","UH-90","UtilityHelo1"},
   {"Vagrant","VT-7","VTOLTrainer1"},
   {"Compass","T/A-30","trainer"},
  };
  static string AircraftName(string text){string n=" "+SpeechText.Normalize(text)+" ";for(int i=0;i<AircraftNames.GetLength(0);i++)for(int j=0;j<3;j++)if(n.Contains(" "+SpeechText.Normalize(AircraftNames[i,j])+" "))return AircraftNames[i,0];return null;}
  internal static bool IdentifiedSource(Snapshot s,ContactInfo c)=>c.IsAircraft&&!c.IsMissile&&(c.Observed||c.LastSpottedTime>0&&s.Time>=c.LastSpottedTime&&s.Time-c.LastSpottedTime<=120);
  internal static string LaunchAircraft(Snapshot s,RadioEvent evt){
   if(s==null||evt.AttackerId==0)return null;ContactInfo? observed=null;foreach(var c in s.Contacts)if(c.Id==evt.AttackerId&&IdentifiedSource(s,c)){observed=c;break;}if(!observed.HasValue)return null;
   foreach(var u in s.UnitLifecycles)if(u.Id==evt.AttackerId){if(u.IsFriendly||!u.IsAircraft||u.IsMissile)return null;return AircraftName(u.ModelName+" "+u.TypeCode+" "+u.DefinitionKey)??"aircraft";}
   return AircraftName(observed.Value.DisplayName)??"aircraft";
  }
  internal static string LaunchTrack(Snapshot s,RadioEvent evt){if(LaunchAircraft(s,evt)==null)return null;foreach(var c in s.Contacts)if(c.Id==evt.AttackerId&&IdentifiedSource(s,c))return FriendlyTacticalRegistry.Current.EnsureHostileTrack(new UnitLifecycleInfo{Id=c.Id,Position=c.Position,IsAircraft=true});return null;}
  internal static string Text(string controller,string name,bool nuclear)=>"Any units in the vicinity of "+name+", "+controller+". "+(nuclear?"Immediate warning! Nuclear weapon inbound!":"Be advised, you have hostile missiles incoming.");
 }
}
