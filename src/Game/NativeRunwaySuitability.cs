using System;
namespace RadioChatter.Game {
 internal sealed partial class GameAdapter {
  // Use the same aircraft/runway suitability rule as the native landing AI.
  // Recovery vectors and tower clearances must not send a jet to a short strip
  // merely because that strip is the nearest named location.
  internal static bool NativeRunwaySuitable(Aircraft aircraft,Airbase.Runway runway,bool arrival){
   if(aircraft==null||runway==null)return false;
   try{
    var p=aircraft.GetAircraftParameters();if(p==null||aircraft.definition==null)return false;
    var query=new RunwayQuery{RunwayType=arrival?RunwayQueryType.Landing:RunwayQueryType.Takeoff,MinSize=p.verticalLanding?aircraft.definition.length:p.takeoffDistance,LandingSpeed=p.verticalLanding?0:p.landingSpeed,TailHook=aircraft.weaponManager!=null&&aircraft.weaponManager.HasTailHook()};
    return runway.IsSuitable(query);
   }catch{return false;}
  }
 }
}
