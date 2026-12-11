using System;using System.Reflection;using HarmonyLib;using RadioChatter.Comms;
namespace RadioChatter.Game {
 internal static partial class NavalNativeTelemetry {
  private static readonly FieldInfo AmmoHardpoint=AccessTools.Field(typeof(Weapon),"hardpoint");
  internal static int AmmoClass(WeaponInfo info){if(info==null)return -1;if(info.gun)return 0;if(info.missile){float air=Math.Max(info.effectiveness.antiAir,info.effectiveness.antiMissile),surface=info.effectiveness.antiSurface;if(air>0&&air>surface)return 1;if(surface>0&&surface>air)return 2;return 3;}return info.bomb||info.glideBomb?3:-1;}
  private static void ObserveAmmunition(Ship ship,uint id,float now){
   if(!NavalEvidence.Current.Ships.TryGetValue(id,out var fact))return;
   var a=new NavalAmmoSnapshot{At=now,Known=ship.weaponStations!=null,Requested=ship.HasRequestedRearm};int hash=17,count=0;long capacity=0;
   if(ship.weaponStations!=null)foreach(var station in ship.weaponStations){
    if(station==null){a.Known=false;continue;}if(station.Cargo)continue;var info=station.WeaponInfo;
    if(info==null){a.Known=false;continue;}int group=AmmoClass(info);if(group<0){if(info.energy)a.Known=false;continue;}
    a.Reloading|=station.Reloading;if(station.Weapons==null||station.Weapons.Count==0){a.Known=false;continue;}
    foreach(var weapon in station.Weapons){
     if(weapon==null||AmmoHardpoint==null||!weapon.IsAttached()||!weapon.gameObject.activeInHierarchy){a.Known=false;continue;}
     var hardpoint=AmmoHardpoint.GetValue(weapon) as Hardpoint;if(hardpoint!=null&&hardpoint.part is ShipPart part&&part.IsCriticallyDamaged()){a.Known=false;continue;}
     if(AmmoClass(weapon.info)!=group){a.Known=false;continue;}
     int remaining=weapon.GetAmmoTotal(),full=weapon.GetFullAmmo();if(full<=0||remaining<0||remaining>full){a.Known=false;continue;}
     unchecked{hash=hash*31+station.Number;hash=hash*31+weapon.GetInstanceID();hash=hash*31+full;hash=hash*31+group;}
     var bucket=a.Buckets[group];bucket.Remaining+=remaining;bucket.Capacity+=full;a.Buckets[group]=bucket;capacity+=full;count++;
    }
   }
   a.Loadout=hash;a.Known&=count>0&&capacity>0;fact.Ammunition=a;
  }
 }
}
