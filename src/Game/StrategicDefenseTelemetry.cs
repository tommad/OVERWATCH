using System;using System.Reflection;using RadioChatter.Comms;using UnityEngine;
namespace RadioChatter.Game {
 internal static class StrategicDefenseTelemetry {
  static readonly FieldInfo Capturable=typeof(Capture).GetField("capturable",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
  internal static void Fill(Snapshot snapshot,FactionHQ local){
   if(local==null)return;var all=MissionManager.GetAllAirbase();if(all==null)return;
   snapshot.BaseControlFactionId=local.GetInstanceID();
   foreach(var pair in all){var b=pair.Value;if(b==null)continue;
    snapshot.BaseControls.Add(new BaseControlInfo{Id=b.GetInstanceID(),Name=RadioLocation.Name(b.SavedAirbase==null?null:b.SavedAirbase.DisplayName,b.name),Friendly=b.CurrentHQ==local,Disabled=b.disabled,IsCarrier=b.AttachedAirbase});
    if(b.AttachedAirbase||b.runways==null||b.runways.Length==0)continue;
    var c=b.capture;float balance=c==null?float.NaN:c.controlBalance;float radius=((ICapturable)b).CaptureRange;
    snapshot.StrategicDefenses.Add(new StrategicDefenseInfo{Id=b.GetInstanceID(),Name=RadioLocation.Name(b.SavedAirbase==null?null:b.SavedAirbase.DisplayName,b.name),
     Position=GameAdapter.ToGPos(global::GlobalPositionExtensions.GlobalPosition(b.center!=null?b.center:b.transform)),CaptureRadiusM=radius,
     Friendly=b.CurrentHQ==local,Disabled=b.disabled,Capturable=c!=null&&Capturable!=null&&(bool)Capturable.GetValue(c),ControlKnown=c!=null&&!float.IsNaN(balance)&&!float.IsInfinity(balance)&&balance>=0&&balance<=1&&radius>0,ControlBalance=balance});
   }
  }
 }
}
