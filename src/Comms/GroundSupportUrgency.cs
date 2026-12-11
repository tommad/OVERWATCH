using System.Collections.Generic;
namespace RadioChatter.Comms
{
    internal sealed class GroundSupportUrgency
    {
        private readonly HashSet<uint> _attacked = new HashSet<uint>();
        private float _first, _last;
        private int _spacedHits;
        public void Attack(uint unit, float now)
        {
            if (_spacedHits == 0 || now - _last > 20f)
            { _first = now; _last = now; _spacedHits = 1; _attacked.Clear(); }
            else if (now - _last >= 4f) { _spacedHits++; _last = now; }
            _attacked.Add(unit);
        }
        public bool IsUrgent(float now, bool nearBase, bool hasLoss)
        {
            if (_spacedHits == 0 || now - _last > 20f) return false;
            return hasLoss || _attacked.Count >= 2 ||
                (_spacedHits >= (nearBase ? 3 : 4) && _last - _first >= (nearBase ? 8f : 12f));
        }
    }
}
