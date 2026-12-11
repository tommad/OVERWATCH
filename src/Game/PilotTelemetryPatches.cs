using HarmonyLib;
using RadioChatter.Comms;
using UnityEngine;
namespace RadioChatter.Game {
    internal struct PilotDamageCapture {internal Aircraft Aircraft;internal float Before;internal bool Critical;}
    [HarmonyPatch(typeof(UnitPart),"ApplyDamage")]
    internal static class PilotPartDamagePatch {
        private static void Prefix(UnitPart __instance,bool ___criticalPart,out PilotDamageCapture __state) {
            __state=default;var aircraft=__instance==null?null:__instance.parentUnit as Aircraft;
            if(!WeaponPatchHelpers.IsFriendlyAiAircraft(aircraft)||aircraft.HasEjected()||aircraft.IsLanded()||__instance.IsDetached())return;
            __state=new PilotDamageCapture{Aircraft=aircraft,Before=__instance.hitPoints,Critical=___criticalPart};
        }
        private static void Postfix(UnitPart __instance,PilotDamageCapture __state) {
            var a=__state.Aircraft;if(a==null||a.disabled||a.HasEjected())return;
            float detached=a.partDamageTracker==null?0:a.partDamageTracker.GetDetachedRatio();
            int rank=PilotEventMemory.Severity(__state.Before,__instance.hitPoints,detached,__state.Critical);
            PilotTelemetryPatchHelpers.Emit(a,rank);
        }
    }
    [HarmonyPatch(typeof(Aircraft),"StartEjectionSequence")]
    internal static class PilotActualEjectionPatch {
        private static void Prefix(Aircraft __instance,out bool __state) {
            __state=false;if(!WeaponPatchHelpers.IsFriendlyAiAircraft(__instance)||__instance.HasEjected()||__instance.pilots==null)return;
            foreach(var p in __instance.pilots)if(p!=null&&!p.dead&&p.HasEjectionSeat()){__state=true;break;}
        }
        private static void Postfix(Aircraft __instance,bool __state) {if(__state&&__instance!=null&&__instance.HasEjected())PilotTelemetryPatchHelpers.Emit(__instance,4);}
    }
    internal static class PilotTelemetryPatchHelpers {
        internal static void Emit(Aircraft a,int rank) {
            if(rank==0||Plugin.Cfg==null||!Plugin.Cfg.Enabled.Value||!Plugin.Cfg.BattlefieldChatter.Value)return;
            uint id=GameAdapter.PersistentId(a);string name=FriendlyTacticalRegistry.Current.AirCallsign(id);if(string.IsNullOrEmpty(name))return;
            bool crewAlive=false;if(a.pilots!=null)foreach(var p in a.pilots)if(p!=null&&!p.dead){crewAlive=true;break;}if(!crewAlive)return;
            if(!PilotEventMemory.Offer(id,rank,Time.timeSinceLevelLoad))return;
            RadioEventBus.Enqueue(new RadioEvent{Type=RadioEventType.FriendlyPilotEvent,SubjectId=id,SubjectName=name,SubjectIsAircraft=true,SubjectIsFriendly=true,PilotRank=rank,Text=rank==4?"air_eject":rank==3?"air_critical":rank==2?"air_damage_urgent":"air_damage_controlled"});
        }
    }
}
