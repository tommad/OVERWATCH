using System;using System.Collections.Generic;using RadioChatter.Game;
namespace RadioChatter.Comms {
 internal sealed class NavalShipFact {
  internal int SupplySerial;internal uint SupplySource;internal float SupplyAt=float.NegativeInfinity,SupplyQuantity;internal bool SupplyStores;
  internal NavalAmmoSnapshot Ammunition;internal float CannonAt=float.NegativeInfinity;internal bool CrewCanTransmit;internal float FounderingAt=float.NegativeInfinity,SinkingRadioUntil=float.NegativeInfinity;
  internal float ConditionAt=float.NegativeInfinity,ControlCapacity;internal bool ControlCapacityKnown,FloodWorsening;internal int BurningCompartments;internal readonly Queue<Tuple<float,float>> BuoyancyHistory=new Queue<Tuple<float,float>>();
  internal uint MissileHitSerial;internal float LastMissileHit=float.NegativeInfinity;internal bool FirePresent,Flooding,DamageControl,ConditionKnown;internal float BuoyancyFraction=1;internal readonly HashSet<uint> HitMissiles=new HashSet<uint>();internal readonly Queue<uint> HitMissileOrder=new Queue<uint>();
  internal uint Id,Contact,FireTarget,Missile;internal GPos Position;internal string ContactKind,FireKind;internal float At,Damage,ContactAt=float.NegativeInfinity,FireAt=float.NegativeInfinity,MissileAt=float.NegativeInfinity,MissileDistance=float.PositiveInfinity,LastHit=float.NegativeInfinity,LastAttack=float.NegativeInfinity;internal bool Disabled,Destroyed,Brace,AntiShip,ImpactLikely;
  internal readonly HashSet<uint> SurfaceCombatants=new HashSet<uint>();internal readonly Dictionary<uint,float> Attackers=new Dictionary<uint,float>();internal readonly Dictionary<uint,string> Kinds=new Dictionary<uint,string>();
 }
 internal sealed class NavalEvidence {
  internal static readonly NavalEvidence Current=new NavalEvidence();internal readonly Dictionary<uint,NavalShipFact> Ships=new Dictionary<uint,NavalShipFact>();internal readonly HashSet<uint> Dead=new HashSet<uint>();private readonly Queue<uint> _deadOrder=new Queue<uint>();private float _clock;
  internal int Epoch{get;private set;}internal void Reset(){Ships.Clear();Dead.Clear();_deadOrder.Clear();_clock=0;Epoch++;}
  private bool Clock(float now){if(float.IsNaN(now)||float.IsInfinity(now))return false;if(now<_clock)Reset();_clock=now;return true;}
  private NavalShipFact Get(uint id,float now){if(id==0||!Clock(now))return null;if(!Ships.TryGetValue(id,out var s)){if(Ships.Count>=128)return null;Ships[id]=s=new NavalShipFact{Id=id};}return s;}
  internal void Observe(uint id,float now,GPos position,float damage,bool disabled,bool destroyed){var s=Get(id,now);if(s==null)return;s.At=now;s.Position=position;s.Damage=float.IsNaN(damage)||float.IsInfinity(damage)?0:Math.Max(0,Math.Min(1,damage));s.Disabled=disabled;s.Destroyed|=destroyed;if(destroyed)Destroyed(id,now);}
  internal bool SupplyReceived(uint id,uint source,float now,float quantity,bool stores){
   if(id==0||float.IsNaN(quantity)||float.IsInfinity(quantity)||quantity<=0||!Clock(now)||Dead.Contains(id)||!Ships.TryGetValue(id,out var s)||s.Disabled||s.Destroyed||now<s.At)return false;
   s.SupplySerial++;s.SupplySource=source;s.SupplyAt=now;s.SupplyQuantity=quantity;s.SupplyStores=stores;return true;
  }
  internal void Foundering(uint id,float now){var s=Get(id,now);if(s!=null&&float.IsNegativeInfinity(s.FounderingAt)){s.FounderingAt=now;if(s.CrewCanTransmit&&now>=s.At&&now-s.At<=2)s.SinkingRadioUntil=now+20;}}
  internal bool SinkingTransmission(uint id,float now){
   if(!Ships.TryGetValue(id,out var s)||now<s.FounderingAt||now-s.FounderingAt>20)return false;
   // A confirmed radio-capable crew gets one bounded final transmission even after the
   // disabled hull leaves UnitRegistry. Queued speech no longer dies with a two-second snapshot.
   if(float.IsNegativeInfinity(s.SinkingRadioUntil)&&s.CrewCanTransmit&&now>=s.At&&now-s.At<=2)s.SinkingRadioUntil=s.FounderingAt+20;
   return now<=s.SinkingRadioUntil;
  }
  internal void Attack(uint id,uint attacker,float now,string kind,bool hit,bool surfaceCombatant=false){var s=Get(id,now);if(s==null||attacker==0||attacker==id||Dead.Contains(id)||Dead.Contains(attacker))return;s.LastAttack=now;if(hit)s.LastHit=now;if(s.Attackers.Count>=16&&!s.Attackers.ContainsKey(attacker))return;s.Attackers[attacker]=now;s.Kinds[attacker]=kind;if(surfaceCombatant)s.SurfaceCombatants.Add(attacker);}
  internal bool MissileDamage(uint id,uint projectile,float now,float amount){
   if(projectile==0||Dead.Contains(id)||float.IsNaN(amount)||float.IsInfinity(amount)||amount<=0)return false;var s=Get(id,now);if(s==null||s.Destroyed||s.Disabled)return false;
   if(!s.HitMissiles.Add(projectile))return false;s.HitMissileOrder.Enqueue(projectile);while(s.HitMissileOrder.Count>128)s.HitMissiles.Remove(s.HitMissileOrder.Dequeue());s.MissileHitSerial++;s.LastMissileHit=s.LastHit=now;return true;
  }
  internal void Condition(uint id,float now,bool fire,bool flooding,bool control,float buoyancy,int burningCompartments=0,float controlCapacity=float.NaN){
   var s=Get(id,now);if(s==null||float.IsNaN(buoyancy)||float.IsInfinity(buoyancy))return;
   if(now-s.ConditionAt>2)s.BuoyancyHistory.Clear();
   s.ConditionAt=now;s.ConditionKnown=true;s.FirePresent=fire;s.Flooding=flooding;s.DamageControl=control;s.BuoyancyFraction=Math.Max(0,Math.Min(1,buoyancy));s.BurningCompartments=fire?Math.Max(1,burningCompartments):0;
   s.ControlCapacityKnown=!float.IsNaN(controlCapacity)&&!float.IsInfinity(controlCapacity);s.ControlCapacity=s.ControlCapacityKnown?controlCapacity:0;
   s.BuoyancyHistory.Enqueue(Tuple.Create(now,s.BuoyancyFraction));while(s.BuoyancyHistory.Count>12||s.BuoyancyHistory.Count>1&&now-s.BuoyancyHistory.Peek().Item1>5)s.BuoyancyHistory.Dequeue();
   var first=s.BuoyancyHistory.Peek();float elapsed=now-first.Item1;s.FloodWorsening=flooding&&elapsed>=3&&first.Item2-s.BuoyancyFraction>.008f&&(first.Item2-s.BuoyancyFraction)/elapsed>.002f;
  }
  internal void Cannon(uint id,float now){var s=Get(id,now);if(s!=null&&!Dead.Contains(id))s.CannonAt=now;}
  internal void Contact(uint id,uint target,float now,string kind,bool fired){var s=Get(id,now);if(s==null||target==0||target==id||Dead.Contains(id)||Dead.Contains(target))return;if(fired){s.FireTarget=target;s.FireKind=kind;s.FireAt=now;}else{s.Contact=target;s.ContactKind=kind;s.ContactAt=now;}}
  internal void Inbound(uint id,uint missile,float now,float distance,float closing,bool antiShip,bool impactLikely=false){var s=Get(id,now);if(s==null||missile==0||Dead.Contains(id)||Dead.Contains(missile))return;if(float.IsNaN(distance)||float.IsInfinity(distance)||float.IsNaN(closing)||float.IsInfinity(closing)||distance<=0||distance>12000||closing<20){if(s.Missile==missile){s.MissileAt=float.NegativeInfinity;s.Brace=s.ImpactLikely=false;}return;}if(s.Missile!=missile&&now-s.MissileAt<2&&s.MissileDistance<distance&&(!impactLikely||s.ImpactLikely))return;s.Missile=missile;s.MissileAt=now;s.MissileDistance=distance;s.AntiShip=antiShip;s.ImpactLikely=impactLikely;s.Brace=distance<3000&&distance/closing<=6;}
  internal void Destroyed(uint id,float now){if(id==0||!Clock(now))return;if(Dead.Add(id)){_deadOrder.Enqueue(id);while(_deadOrder.Count>4096)Dead.Remove(_deadOrder.Dequeue());}if(Ships.TryGetValue(id,out var s))s.Destroyed=true;}
  internal bool Alive(uint id,float now)=>Ships.TryGetValue(id,out var s)&&!s.Destroyed&&!s.Disabled&&!Dead.Contains(id)&&now>=s.At&&now-s.At<=3;
  internal bool MissileLive(NavalShipFact s,float now)=>s.Missile!=0&&!Dead.Contains(s.Missile)&&now>=s.MissileAt&&now-s.MissileAt<=2;
 }
}
