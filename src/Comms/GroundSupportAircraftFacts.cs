using RadioChatter.Game;
namespace RadioChatter.Comms
{
    internal static class GroundSupportAircraftFacts
    {
        // Match only the most recent still-active, recently reported attacker.
        // A generic aircraft category does not establish a fast-moving jet.
        internal static string TypeFor(Snapshot snapshot,GroundSupportGroup group,float now)
        {
            uint latest=0;float reported=float.NegativeInfinity;
            foreach(uint id in group.Threats.ActiveIds)
            {
                float at=group.Threats.LastAttackAt(id);
                if(at>reported&&now>=at&&now-at<=20f){latest=id;reported=at;}
            }
            if(latest==0)return "unknown";
            foreach(var unit in snapshot.UnitLifecycles)
                if(unit.Id==latest)return IsFastMover(unit)?"fast_mover":"other";
            return "unknown";
        }
        internal static bool IsFastMover(UnitLifecycleInfo unit)
        {
            if(!unit.IsAircraft||unit.IsFriendly||unit.Disabled||unit.IsHelicopter||unit.IsCargoAircraft)return false;
            string role=CallsignRoster.Role(unit);
            switch(role)
            {
                case "fighter":case "interceptor":case "fleet-interceptor":case "heavy-multirole":
                case "compass":case "vagrant":case "supersonic-bomber":case "strategic-bomber":return true;
                case "cargo":case "awacs":case "electronic-warfare":case "excluded":
                case "light-coin":case "cavalier":case "heavy-vtol":
                case "transport-helicopter":case "scout-helicopter":case "attack-helicopter":case "heavy-attack-helicopter":return false;
                default:return unit.Velocity.sqrMagnitude>=100f*100f;
            }
        }
    }
}
