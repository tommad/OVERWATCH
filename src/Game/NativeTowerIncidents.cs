using System;using System.Collections.Generic;using System.Reflection;using HarmonyLib;using Overwatch.Comms;using UnityEngine;
namespace Overwatch.Game {
 internal static class NativeTowerIncidents {
  internal static readonly Dictionary<int,TowerIncidentFact> Stations=new Dictionary<int,TowerIncidentFact>();
  internal static bool LocalOffline;
  static readonly FieldInfo Tower=typeof(Airbase).GetField("tower",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);
  static readonly FieldInfo Target=typeof(Missile).GetField("target",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);static float Clock=-1;
  static readonly Dictionary<int,string> LinkStatus=new Dictionary<int,string>();
  internal static bool IsMaris(string name){var n=SpeechText.Normalize(name);return n=="maris"||n=="maris airport"||n=="maris airbase"||n=="maris international airport";}
  internal static void Begin(bool mission,float now){if(!mission||now<Clock){Stations.Clear();LinkStatus.Clear();LocalOffline=false;TowerIncidentPlayback.Reset();NuclearTowerTelemetry.Evidence.Reset();}Clock=now;}
  internal static bool Enabled=>Plugin.Cfg!=null&&Plugin.Cfg.RecordedRadioEnabled.Value;
  internal static bool IsControlTowerName(string value){string n=SpeechText.Normalize(value);return n=="control tower"||n=="air traffic control tower";}
  internal static Building ResolveTower(Airbase b,out string source){
   source="native";var linked=Tower?.GetValue(b) as Building;if(linked!=null)return linked;
   var members=b.buildings;if(members==null){source="missing native building roster";return null;}
   if(b.MapTower!=null&&members.Contains(b.MapTower)){source="native map-tower member";return b.MapTower;}
   string saved=b.SavedAirbase==null?null:b.SavedAirbase.Tower;
   if(!string.IsNullOrWhiteSpace(saved))foreach(var member in members)if(member!=null&&string.Equals(member.UniqueName,saved,StringComparison.Ordinal)){source="saved tower identity";return member;}
   Building candidate=null;foreach(var member in members){if(member==null||!IsControlTowerName(GameAdapter.DisplayName(member)))continue;if(candidate!=null){source="ambiguous control towers";return null;}candidate=member;}
   source=candidate==null?"no control tower in native building roster":"unique native control-tower member";return candidate;
  }
  internal static void Damage(uint towerId,float now,float amount,uint projectile,bool nuclear){
   if(towerId==0||!(amount>0)||float.IsInfinity(amount))return;
   foreach(var f in Stations.Values){
    if(!f.Friendly||!f.Known||f.Offline||f.TowerId!=towerId)continue;
    NuclearTowerTelemetry.Evidence.Damage(towerId,now,amount,nuclear);
    if(f.Hit(towerId,projectile,now))
     Plugin.Log?.LogInfo("Tower strike: "+f.Name+"; tower="+towerId+"; missile="+projectile+"; nuclear="+nuclear);
   }
  }
  static bool Loss(TowerIncidentFact f,float now,string source){
   if(!f.ConfirmStrike(now,NuclearTowerTelemetry.Loss(f.TowerId,now)))return false;
   Plugin.Log?.LogInfo("Tower telemetry: confirmed destruction of "+f.Name+"; tower="+f.TowerId+"; nuclear="+f.NuclearLoss+"; source="+source);
   return true;
  }
  internal static bool ConfirmedDestroyed(uint towerId,float now){
   if(towerId==0)return false;
   bool confirmed=false;
   foreach(var f in Stations.Values)if(f.Friendly&&f.Known&&f.TowerId==towerId)confirmed|=Loss(f,now,"unit destruction hook");
   return confirmed;
  }
  internal static void Collect(float now){
   if(!Enabled||!GameManager.GetLocalHQ(out var hq)||hq==null)return;
   var all=MissionManager.GetAllAirbase();if(all==null)return;
   foreach(var pair in all){var b=pair.Value;if(b==null||b.AttachedAirbase)continue;
    string name=InvernoAirfield.Name(b);
    var tower=ResolveTower(b,out string source);int id=b.GetInstanceID();if(!Stations.TryGetValue(id,out var f))Stations[id]=f=new TowerIncidentFact{AirbaseId=id,Name=name};
    f.Friendly=b.CurrentHQ==hq;string status="friendly="+f.Friendly+"; tower="+(tower==null?"none":GameAdapter.PersistentId(tower).ToString())+"; link="+source;
    if(!LinkStatus.TryGetValue(id,out var oldStatus)||oldStatus!=status){LinkStatus[id]=status;Plugin.Log?.LogInfo("Tower telemetry: "+name+"; "+status);}
    if(tower==null)continue;
    uint towerId=GameAdapter.PersistentId(tower);
    if(towerId==0)continue;
    if(f.TowerId!=0&&f.TowerId!=towerId){
     // Retire old receipts when the game replaces the building at this field.
     f.Friendly=f.FriendlyAtLoss=f.Offline=false;
     Stations[id]=f=new TowerIncidentFact{AirbaseId=id,Name=name,Friendly=b.CurrentHQ==hq};
    }
    f.TowerId=towerId;f.Position=GameAdapter.PositionOf(tower);
    bool alive=!tower.disabled&&tower.unitState!=Unit.UnitState.Destroyed;
    if(alive&&f.Offline)NuclearTowerTelemetry.Evidence.Repair(f.TowerId);
    if(!alive&&f.Known&&!f.Offline)Loss(f,now,"tower state");
    f.Observe(alive);
   }
  }
  internal static void ObserveMissile(Unit unit,float now){
   if(!Enabled||!(unit is Missile m)||m.disabled||!(Target?.GetValue(m) is Building target)||!GameManager.GetLocalHQ(out var hq)||hq==null||m.NetworkHQ==null||m.NetworkHQ==hq)return;
   foreach(var f in Stations.Values){if(!f.Friendly||f.Offline||f.TowerId!=GameAdapter.PersistentId(target))continue;
    var a=GameAdapter.PositionOf(m);var b=f.Position;float dx=b.x-a.x,dy=b.y-a.y,dz=b.z-a.z;float d=Mathf.Sqrt(dx*dx+dy*dy+dz*dz);
    var v=m.rb==null?Vector3.zero:m.rb.velocity;float closing=d<1?0:(v.x*dx+v.y*dy+v.z*dz)/d;
    if(d<8000&&closing>30&&d/closing<25&&a.y-b.y<1200)f.LastInbound=now;
   }
  }
  internal static void Disabled(Airbase b,Unit unit){
   if(!Enabled||!MissionManager.IsRunning||b==null||unit==null||(!unit.disabled&&unit.unitState!=Unit.UnitState.Destroyed)||!GameManager.GetLocalHQ(out var hq)||b.CurrentHQ!=hq)return;
   string name=InvernoAirfield.Name(b);
   int id=b.GetInstanceID();Stations.TryGetValue(id,out var f);var tower=ResolveTower(b,out var source);uint unitId=GameAdapter.PersistentId(unit);
   if(unitId==0||tower!=unit&&(tower!=null||f==null||f.TowerId!=unitId))return;
   if(f==null)Stations[id]=f=new TowerIncidentFact{AirbaseId=id,Name=name};
   f.Friendly=true;f.TowerId=unitId;f.Position=GameAdapter.PositionOf(unit);
   Loss(f,GameAdapter.NativeRadioTime(),"native disabled callback, "+source);
  }
 }
 [HarmonyPatch(typeof(Airbase),"Airbase_OnTowerDisabled")]
 internal static class TowerIncidentDisabledPatch {
  static void Postfix(Airbase __instance,Unit __0){try{NativeTowerIncidents.Disabled(__instance,__0);}catch(Exception e){Plugin.Log?.LogDebug("Tower incident telemetry: "+e.GetType().Name);}}
 }
}

