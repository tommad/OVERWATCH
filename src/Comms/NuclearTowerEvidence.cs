using System;using System.Collections.Generic;
namespace RadioChatter.Comms {
 internal sealed class NuclearTowerEvidence {
  readonly Dictionary<uint,float> _projectiles=new Dictionary<uint,float>();readonly Dictionary<uint,float> _damaged=new Dictionary<uint,float>();
  float _clock=-1;
  internal void Reset(){_projectiles.Clear();_damaged.Clear();_clock=-1;}
  void Clock(float now){if(now<_clock)Reset();_clock=now;}
  internal void Detonated(uint id,float now,bool nuclear,bool armed){Clock(now);if(id==0||!nuclear||!armed)return;if(_projectiles.Count>256)_projectiles.Clear();_projectiles[id]=now;}
  internal bool Projectile(uint id,float now){Clock(now);return id!=0&&_projectiles.TryGetValue(id,out float at)&&now>=at&&now-at<=8;}
  internal void Damage(uint tower,uint projectile,float now,float amount){if(tower==0||float.IsNaN(amount)||float.IsInfinity(amount)||amount<=0||!Projectile(projectile,now))return;if(_damaged.Count>256)_damaged.Clear();_damaged[tower]=now;}
  internal bool CausedLoss(uint tower,uint currentProjectile,float now){if(Projectile(currentProjectile,now))return true;return tower!=0&&_damaged.TryGetValue(tower,out float at)&&now>=at&&now-at<=3;}
 }
}
