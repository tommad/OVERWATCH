using RadioChatter.Game;
namespace RadioChatter.Comms{
 internal static class CounterBatteryPolicy{
  // Internal damage attribution can identify the gun to the game. It does not
  // establish that the friendly crew has observed its distant firing position.
  internal static bool IsIndirectSource(Snapshot snapshot,uint id){
   if(snapshot==null||id==0)return false;
   foreach(var unit in snapshot.UnitLifecycles)if(unit.Id==id)return !unit.IsFriendly&&unit.IsGroundVehicle&&CallsignRoster.Role(unit)=="artillery";
   return false;
  }
  internal static bool IsIndirectAttack(Snapshot snapshot,RadioEvent evt){
   if(snapshot==null||evt.AttackerId==0)return false;
   foreach(var unit in snapshot.UnitLifecycles)if(unit.Id==evt.AttackerId)return !unit.IsFriendly&&unit.IsGroundVehicle&&CallsignRoster.Role(unit)=="artillery";
   string description=SpeechText.Normalize(evt.AttackerDescription);
   return description.StartsWith("enemy ground vehicle ")&&System.Text.RegularExpressions.Regex.IsMatch(description,@"\b(mlrs|mart[0-9]*|artillery|howitzer)\b");
  }
  internal static bool Located(Snapshot snapshot,uint id){
   if(snapshot==null)return false;
   foreach(var c in snapshot.Contacts)if(c.Id==id&&c.Observed&&!c.IsMissile)return true;
   return false;
  }
 }
}
