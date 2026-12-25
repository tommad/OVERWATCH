using System;
using System.Collections.Generic;

namespace Overwatch.Comms
{
    // The shockwave may outlive the missile. Store its own identity rather than
    // guessing by blast size, proximity or the last weapon fired by the owner.
    internal struct TowerBlast
    {
        internal readonly uint Projectile, Owner;
        internal readonly bool Nuclear;
        internal TowerBlast(uint projectile, uint owner, bool nuclear, bool armed)
        {
            Projectile = armed ? projectile : 0;
            Owner = owner;
            Nuclear = armed && projectile != 0 && nuclear;
        }
        internal bool Matches(uint dealer) => Projectile != 0 && Owner == dealer;
    }

    internal sealed class NuclearTowerEvidence
    {
        readonly Dictionary<uint,float> _projectiles = new Dictionary<uint,float>();
        readonly Dictionary<uint,float> _damaged = new Dictionary<uint,float>();
        readonly Dictionary<int,TowerBlast> _waves = new Dictionary<int,TowerBlast>();
        float _clock = -1;
        internal void Reset() { _projectiles.Clear(); _damaged.Clear(); _waves.Clear(); _clock = -1; }
        void Clock(float now) { if (now < _clock) Reset(); _clock = now; }
        internal void Attach(int wave, uint owner, TowerBlast blast)
        {
            if (blast.Matches(owner)) _waves[wave] = blast;
            else _waves.Remove(wave);
        }
        internal void Destroy(int wave) => _waves.Remove(wave);
        internal TowerBlast Source(int wave) => _waves.TryGetValue(wave, out var source) ? source : default;
        internal void Detonated(uint id, float now, bool nuclear, bool armed)
        {
            Clock(now);
            if (id == 0) return;
            if (!nuclear || !armed) { _projectiles.Remove(id); return; }
            if (_projectiles.Count > 256) _projectiles.Clear();
            _projectiles[id] = now;
        }
        internal bool Projectile(uint id, float now)
        {
            Clock(now);
            return id != 0 && _projectiles.TryGetValue(id, out float at) && now >= at && now-at <= 8;
        }
        internal void Repair(uint tower) => _damaged.Remove(tower);
        internal void Damage(uint tower, float now, float amount, bool nuclear)
        {
            if (tower == 0 || float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0) return;
            Clock(now);
            // A later conventional hit supersedes an earlier, non-lethal shock.
            if (nuclear) _damaged[tower] = now;
            else _damaged.Remove(tower);
        }
        internal bool CausedLoss(uint tower, uint currentProjectile, float now)
        {
            if (tower == 0) return false;
            if (currentProjectile != 0) return Projectile(currentProjectile, now);
            Clock(now);
            return _damaged.TryGetValue(tower, out float at) && now >= at && now-at <= 3;
        }
    }
}
