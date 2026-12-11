using System.Reflection;
using HarmonyLib;
namespace RadioChatter.Game {
 internal static class NativeMovementGoal {
  static readonly FieldInfo Command=AccessTools.Field(typeof(UnitCommand),"currentCommand");
  internal static bool Try(Unit unit,out GPos goal){
   goal=default(GPos);if(!(unit is GroundVehicle ground)||ground.UnitCommand==null||Command==null)return false;
   if(!(Command.GetValue(ground.UnitCommand) is UnitCommand.Command order)||order.time<=0)return false;
   goal=new GPos((float)order.position.x,(float)order.position.y,(float)order.position.z);
   return RadioChatter.Comms.MapTaskBoardPolicy.Finite(goal);
  }
 }
}
