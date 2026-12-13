using System;using System.Collections.Generic;using System.Text.RegularExpressions;using RadioChatter.Game;using RadioChatter.Speech;using UnityEngine;
namespace RadioChatter.Comms {
 internal static class RecordedControllerReports {
  private static bool Allowed(string caller,string controller)=>PlayerCallsignRoster.SlotFor(caller)>0&&string.Equals(controller?.Trim(),"Overwatch",StringComparison.OrdinalIgnoreCase);
  private static bool Finite(GPos p)=>!float.IsNaN(p.x)&&!float.IsNaN(p.y)&&!float.IsNaN(p.z)&&!float.IsInfinity(p.x)&&!float.IsInfinity(p.y)&&!float.IsInfinity(p.z);
  private static string Kind(Snapshot s,ContactInfo c){foreach(var u in s.UnitLifecycles)if(u.Id==c.Id)return u.IsHelicopter?"helicopter":u.IsAircraft?"aircraft":u.IsShip?"vessel":u.IsBuilding?"structure":u.IsGroundVehicle?(GroundThreatCategory.FromRuntime(true,false,false,u.ModelName,u.TypeCode,u.DefinitionKey)=="armor"?"armor":"vehicle"):"target";return c.IsAircraft?"aircraft":"target";}
  private static bool Track(List<string> keys,Snapshot s,ContactInfo c,string prefix="report/contact-track"){
   string name=FriendlyTacticalRegistry.Current.EnsureHostileTrack(new UnitLifecycleInfo{Id=c.Id,Position=c.Position,Disabled=false,IsFriendly=false});if(!int.TryParse((name??"").Replace("Track ",""),out int number)||number<=0)return false;
   keys.Add(prefix);string key="track-number/"+number+"/final";if(CasComponentLibrary.Current.Has(key))keys.Add(key);else{string digits=number.ToString();for(int i=0;i<digits.Length;i++)keys.Add("digit/"+digits[i]+(i==digits.Length-1?"/final":"/continuing"));}return true;
  }
  private static bool Geometry(List<string> keys,Snapshot s,ContactInfo c,bool aspect){
   if(!s.Player.Valid||!Finite(s.Player.Position)||!Finite(c.Position))return false;
   AppendBearingRange(keys,s,c.Position);
   if(c.IsAircraft&&!float.IsNaN(c.AltitudeMslM)&&!float.IsInfinity(c.AltitudeMslM)){
    int level=Math.Max(0,Mathf.RoundToInt(c.AltitudeMslM*(s.Units==UnitsSystem.Imperial?3.28084f:1)/1000f));keys.Add("altitude/"+(s.Units==UnitsSystem.Imperial?"imperial":"metric")+"/"+level);
   }
   if(aspect&&c.IsAircraft&&!float.IsNaN(c.HeadingDeg)&&!float.IsInfinity(c.HeadingDeg)){float delta=Math.Abs(Mathf.DeltaAngle(c.HeadingDeg,GPos.Bearing(c.Position,s.Player.Position)));keys.Add("aspect/"+(delta<45?"hot":delta>135?"cold":"flanking"));}
   return true;
  }
  internal static void AppendBearingRange(List<string> keys, Snapshot snapshot, GPos destination) {
   bool imperial = snapshot.Units == UnitsSystem.Imperial;
   int bearing = Mathf.RoundToInt(GPos.Bearing(snapshot.Player.Position, destination)) % 360;
   int distance = Math.Max(1, Mathf.RoundToInt(GPos.Distance2D(snapshot.Player.Position, destination) / (imperial ? 1852f : 1000f)));
   keys.Add("bearing/" + bearing.ToString("000"));
   string range = "range/" + (imperial ? "imperial" : "metric") + "/" + distance;
   if (CasComponentLibrary.Current.Has(range)) { keys.Add(range); return; }
   keys.Add("report/range");
   foreach (char digit in distance.ToString()) keys.Add("digit/" + digit + "/continuing");
   keys.Add(imperial ? "report/nautical-miles" : "report/klicks");
  }
  internal static bool Contact(Snapshot s,ContactInfo c,bool vector,string caller,string controller,out string text){
   text=null;if(!Allowed(caller,controller)||!c.Observed||c.Id==0||c.IsMissile)return false;
   var keys=new List<string>{vector?"report/vector":"report/picture","count/"+Kind(s,c)+"/1"};if(!Track(keys,s,c)||!Geometry(keys,s,c,true))return false;
   if(!CasComponentLibrary.Current.Register(caller+", "+controller+". ",keys,out var body))return false;text=caller+", "+controller+". "+body;return true;
  }
  internal static bool Critical(Snapshot s,RadioEvent evt,string caller,string controller,out string text){
   text=null;if(!string.Equals(controller?.Trim(),"Overwatch",StringComparison.OrdinalIgnoreCase))return false;
   var bank=CasComponentLibrary.Current;var target=CriticalThreatPolicy.TargetBase(s,evt);var keys=new List<string>();
   if(!target.HasValue)return false;
   if(!evt.SubjectIsMissile)keys.Add("alert/incoming-missiles");
   if(!target.HasValue&&evt.SubjectIsFriendly)keys.Add("report/friendly-forces");
   string aircraft=CriticalThreatPolicy.LaunchAircraft(s,evt);if(aircraft!=null){string sourceKey="alert/source/"+aircraft.ToLowerInvariant().Replace(" ","-");if(bank.Has(sourceKey))keys.Add(sourceKey);else if(bank.Has("report/launch-source")&&bank.Has("count/aircraft/1")){keys.Add("report/launch-source");keys.Add("count/aircraft/1");}}
   if(aircraft==null&&bank.Has("alert/source-unconfirmed"))keys.Add("alert/source-unconfirmed");
   if(aircraft!=null)foreach(var c in s.Contacts)if(c.Id==evt.AttackerId&&CriticalThreatPolicy.IdentifiedSource(s,c)){if(!Track(keys,s,c,"track/prefix"))return false;break;}

   return evt.SubjectIsMissile?bank.RegisterNuclearAlert(target.Value.Name,keys,out text):bank.RegisterAreaAlert(target.Value.Name,keys,out text);
  }
 }
}
