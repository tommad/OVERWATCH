using System;
using System.Collections.Generic;
using System.Linq;
using Overwatch.Comms;
using Overwatch.Audio;

namespace Overwatch.Game {
 internal static class TowerControlWorld {
  internal static readonly TowerControlSession Session=new TowerControlSession();
  internal static TowerAirspaceLayout Layout=new TowerAirspaceLayout();
  internal static bool Enabled;
  internal static string Guidance;
  static string _signature;static float _clock;static Snapshot _lastSnapshot;
  internal static TowerController Current=>Enabled?Session.Current:null;
  internal static bool Available=>Enabled&&Layout.Sites.Count>0;
  internal static string Display=>Current==null?"NO LOCAL CONTROL":Current.Display+(Current.Operational?"":" / OFFLINE");
  internal static void Reset(){Session.Reset();Layout=new TowerAirspaceLayout();_signature=null;_lastSnapshot=null;Enabled=false;Guidance=null;}
  internal static void Tick(Config config,Snapshot world){
   if(config==null||!config.Enabled.Value||!config.TowerAirspaceEnabled.Value||world==null||!world.InMission){Reset();return;}
   if(Enabled&&ReferenceEquals(_lastSnapshot,world)&&world.Time==_clock)return;
   Enabled=true;_lastSnapshot=world;_clock=world.Time;var sites=new List<TowerAirspaceSite>();
   foreach(var field in world.RadioLocations){
    if(field.IsCarrier||ProductionCast.Current.Count>0&&ProductionCast.Current.TowerVoice(field.Name)==null)continue;
    // A cast-free development fixture must supply an actual landing site, not a factory/deployment beach.
    if(ProductionCast.Current.Count==0&&field.Runways==null&&field.LandingPads==null&&!NativeTowerIncidents.Stations.ContainsKey(field.InstanceId))continue;
    bool friendly=world.FriendlyAirbases.Any(x=>x.InstanceId==field.InstanceId);
    bool disabled=false;
    foreach(var control in world.BaseControls)if(control.Id==field.InstanceId){friendly=control.Friendly;disabled=control.Disabled;}
    NativeTowerIncidents.Stations.TryGetValue(field.InstanceId,out var fact);
    if(fact!=null)friendly=fact.Friendly;
    bool operational=!disabled&&(fact==null||!fact.Known||!fact.Offline);
    sites.Add(new TowerAirspaceSite{Id=field.InstanceId,Name=field.Name,Position=field.Position,Radius=field.RadiusM,Friendly=friendly,Operational=operational});
   }
   string signature=world.MissionInstanceId+"/"+world.LocalFactionInstanceId+"/"+string.Join(";",sites.OrderBy(x=>x.Name,StringComparer.Ordinal).Select(x=>x.Id+":"+x.Name+":"+x.Position.x.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+":"+x.Position.z.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+":"+x.Radius.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+":"+x.Friendly+":"+x.Operational));
   if(signature!=_signature){Layout=TowerAirspaceLayout.Build(sites);_signature=signature;}
   Session.Observe(Layout,world,RadioNetPanel.Transmitting);
  }
  internal static bool CanHear(string station,RadioEventType type){
   if(!Available)return string.Equals(station,RadioNetPanel.TowerStation,StringComparison.OrdinalIgnoreCase);
   if(RadioNetPanel.TowerStation=="Carrier Control")return station=="Carrier Control";
   if(Session.CanHear(station,type,_clock))return true;
   // Carrier radios remain attached to their moving ship, separate from land approach sectors.
   return string.Equals(station,"Carrier Control",StringComparison.OrdinalIgnoreCase)&&string.Equals(station,RadioNetPanel.TowerStation,StringComparison.OrdinalIgnoreCase);
  }
  internal static string SpeechKey(string field){
   if(Current!=null&&Current.Approach&&string.Equals(Current.Site.Name,field,StringComparison.OrdinalIgnoreCase))return Current.Key;
   return field;
  }
 }
}
