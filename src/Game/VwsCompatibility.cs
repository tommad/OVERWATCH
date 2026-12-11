using System;using System.Reflection;using HarmonyLib;
namespace RadioChatter.Game {
 internal static class VwsMapObservationPolicy {
  internal static bool Ready(bool unitPresent,bool playerPresent)=>unitPresent&&playerPresent;
 }
 // VWS 1.3.5 dereferences its cached PlayerAircraft before checking NullPosition.
 // Map icons keep updating in the menu/after ejection, producing an exception
 // per icon per frame. Skip only those observations that have no valid subject
 // or no player aircraft. The VWS DLL, configuration and real warnings stay intact.
 [HarmonyPatch]
 internal static class VwsMapObservationGuard {
  static MethodBase _target;static FieldInfo _player;static bool _logged;
  static bool Prepare(){
   var type=AccessTools.TypeByName("NuclearOptionVWS.Plugin");if(type==null)return false;
   _target=AccessTools.Method(type,"ObserveUnitBearingFromMapIcon",new[]{typeof(Unit),typeof(bool)});_player=AccessTools.Field(type,"PlayerAircraft");
   return _target!=null&&_player!=null&&_player.FieldType==typeof(Aircraft);
  }
  static MethodBase TargetMethod()=>_target;
  static bool Prefix(object __instance,Unit __0){
   try{
    var player=_player.GetValue(__instance) as Aircraft;
    bool ready=VwsMapObservationPolicy.Ready(__0!=null,player!=null);
    if(!ready&&!_logged){_logged=true;Plugin.Log?.LogInfo("VWS compatibility: skipped map observations while its player aircraft is unavailable; preventing repeated null-reference errors.");}
    return ready;
   }catch{return true;}
  }
 }
}
