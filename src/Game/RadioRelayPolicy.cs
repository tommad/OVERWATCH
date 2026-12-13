using System;
namespace RadioChatter.Game {
 internal static class RadioRelayPolicy {
  internal static bool Naval(UnitLifecycleInfo u){
   if(!u.IsShip)return false;
   switch(CallsignRoster.Role(u)){
    case "flatdeck":case "fleet-carrier":case "assault-carrier":case "escort-carrier":case "cruiser":case "destroyer":case "frigate":case "corvette":case "large-warship":return true;
    case "medium-warship":case "supply-ship":return u.LengthM>=100;
    default:return false;
   }
  }
  internal static float RangeKm(RadioRelayInfo n,float radar,float air,float naval,float airfield=30,float commandPost=20){float x=n.Airborne?air:n.Naval?naval:n.CommandPost?commandPost:n.Airfield?airfield:radar;return float.IsNaN(x)||float.IsInfinity(x)?30:Math.Max(1,Math.Min(500,x));}
  internal static bool MapVisible(RadioRelayInfo n)=>n.Friendly&&(!n.Airborne||n.Operational);
  internal static string MapLabel(RadioRelayInfo n,float range)=> (n.Airborne?"AIR RELAY":n.Naval?"SHIP RELAY":n.CommandPost?"COMMAND POST":n.Airfield?"AIRFIELD RELAY":"RADIO RELAY")+" · "+(n.Operational?"ACTIVE":"OFFLINE")+" · "+range.ToString("0")+" km RANGE";
 }
}
