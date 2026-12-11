using System;
namespace RadioChatter.Game
{
    internal static class CallsignRoster
    {
        internal static string Role(UnitLifecycleInfo u)
        {
            string n=((u.ModelName??"")+" "+(u.TypeCode??"")+" "+(u.DefinitionKey??"")).ToLowerInvariant();
            if(u.IsGroundVehicle)
            {
                if(Has(n,"jackknife","cev","engineering","repair"))return "engineering";
                if(Has(n,"sam","spaag","air defense","air defence","cram","lads","boltstrike","stratolance","aerosentry","fga-57","afv6 aa","lcv25 aa","6x6_1_aa","radar","fire control"))return "air-defense";
                if(Has(n,"fuel","tanker"))return "fuel";
                if(Has(n,"munitions","ammo"))return "ammunition";
                if(Has(n,"artillery","mlrs","mart"))return "artillery";
                if(Has(n,"recon","mrap"))return "recon";
                if(Has(n,"tank","mbt"))return "armor";
                return Has(n,"apc","ifv","afv","mechanized")?"mechanized":"transport-convoy";
            }
            if(u.IsShip)
            {
                if(Has(n,"cursor","smallcarrier1"))return "flatdeck";
                if(Has(n,"hyperion","fleetcarrier1"))return "fleet-carrier";
                if(Has(n,"annex","assaultcarrier1"))return "assault-carrier";
                if(Has(n,"devotion"))return "escort-carrier";
                if(Has(n,"andromeda"))return "cruiser";
                if(Has(n,"dynamo","destroyer1"))return "destroyer";
                if(Has(n,"argus","ironside","frigate1"))return "frigate";
                if(Has(n,"shard","corvette1"))return "corvette";
                if(Has(n,"styx"))return "missile-cutter";
                if(Has(n,"manticore"))return "gunboat";
                if(Has(n,"atlas","supply","replenish"))return "supply-ship";
                if(Has(n,"otb-31","landingcraft1"))return "landing-craft-specific";
                if(Has(n,"landing","lcu","lcm","lcac","amphib","transport"))return "landing-craft";
                if(Has(n,"patrol","boat","pab","puffer")&&u.LengthM<70)return "patrol-boat";
                return u.LengthM>=100?"large-warship":u.LengthM>=45?"medium-warship":u.LengthM>0?"patrol-boat":"medium-warship";
            }
            if(Has(n,"ufo")||u.ModelName=="???")return "excluded";
            bool medusa=Has(n,"medusa","ew-25","ew1");
            bool chimera=Has(n,"chimera","mc-260","mc260");
            if((medusa||chimera)&&u.HasRadarPayload)return "awacs";
            if(medusa)return "electronic-warfare";
            if(chimera)return "cargo";
            if(Has(n,"cricket","ci-22","coin"))return "light-coin";
            if(Has(n,"cavalier","oa27","oa-27"))return "cavalier";
            if(Has(n,"compass","t/a-30"))return "compass";
            if(Has(n,"vagrant","vt-7","vtoltrainer"))return "vagrant";
            if(Has(n,"darkreach","sfb-81"))return "strategic-bomber";
            if(Has(n,"alkyon","ab-4","fastbomber"))return "supersonic-bomber";
            if(Has(n,"tarantula","vl-49","quadvtol"))return "heavy-vtol";
            if(Has(n,"ibis","uh-90","utilityhelo"))return "transport-helicopter";
            if(Has(n,"eclipse","fs-41","fs41"))return "fleet-interceptor";
            if(Has(n,"knockout","rah-72","rah72"))return "scout-helicopter";
            if(Has(n,"kukri","ah-31","ah31"))return "heavy-attack-helicopter";
            if(Has(n,"ternion","fs-3"))return "heavy-multirole";
            if(Has(n,"ifrit","shrike","f-99","f99","f-22","f22"))return "interceptor";
            if(Has(n,"revoker","vortex","f-16","f16"))return "fighter";
            bool helo=u.IsHelicopter||Has(n,"helicopter","chicane","abyss","apache","ah-","ah64","ah 64","cobra","blackhawk","uh-","mi-","ka-");
            bool cargo=u.IsCargoAircraft||Has(n,"cargo","transport","c-130","c130","c-17","c17","c-5","an-","hercules","globemaster");
            if(helo)return cargo?"transport-helicopter":"attack-helicopter";
            if(cargo)return "cargo";
            if(Has(n,"awacs","early warning","e-3","e-2"))return "awacs";
            if(Has(n,"electronic warfare","ea-","ew aircraft"))return "electronic-warfare";
            if(u.AntiSurface>u.AntiAir||Has(n,"compass","a-10","su-25","attack aircraft"))return "attack-aircraft";
            if(u.AntiAir>.1f||Has(n,"fighter","vortex","revoker","ifrit","darkreach","f-","f/a"))return "fighter";
            return "aircraft";
        }
        private static bool Has(string n,params string[] words){foreach(string w in words)if(n.Contains(w))return true;return false;}
        internal static string Pool(string role,string config)
        {
            string selected=Lookup(config,role);
            if(!string.IsNullOrWhiteSpace(selected))return selected;
            switch(role){case "cargo":return "Bigbird";case "attack-helicopter":return "Cujo";case "transport-helicopter":return "Dustoff";
                case "fighter":return "Viper";case "attack-aircraft":return "Hawg";case "awacs":return "Wizard";case "electronic-warfare":return "Mage";
                case "light-coin":return "Junebug";case "cavalier":return "Mustang";case "compass":return "Colt";case "vagrant":return "Bandit";
                case "strategic-bomber":return "Mystic";case "supersonic-bomber":return "Spectre";case "heavy-vtol":return "Donkey";
                case "fleet-interceptor":return "Maverick";case "interceptor":return "Hornet";case "heavy-multirole":return "Warlock";
                case "heavy-attack-helicopter":return "Gunfighter";case "scout-helicopter":return "Scout";case "control-support":return "Wizard";
                case "engineering":return "Wrench";case "air-defense":return "Sentinel";case "fuel":return "Texaco";case "ammunition":return "Arsenal";
                case "artillery":return "Hammer";case "recon":return "Pathfinder";case "armor":return "Hunter";
                case "mechanized":return "Ghost";case "ground-convoy":case "transport-convoy":return "Packhorse";
                case "flatdeck":return "Flounder";case "fleet-carrier":return "Leviathan";case "assault-carrier":return "Gator";case "escort-carrier":return "Orca";
                case "cruiser":return "Kraken";case "destroyer":return "Barracuda";case "frigate":return "Albacore";case "corvette":return "Mako";
                case "missile-cutter":return "Moray";case "gunboat":return "Stingray";case "supply-ship":return "Manatee";
                case "landing-craft-specific":return "Skipper";
                case "large-warship":return "Leviathan/Kraken";case "medium-warship":return "Barracuda/Albacore";case "patrol-boat":return "Puffer";case "landing-craft":return "Skipper/Gator";default:return "Nomad";}
        }
        internal static string Override(UnitLifecycleInfo u,string config)
        {return Lookup(config,u.TypeCode)??Lookup(config,u.DefinitionKey)??Lookup(config,u.ModelName);}
        private static string Lookup(string config,string key)
        {
            if(string.IsNullOrWhiteSpace(config)||string.IsNullOrWhiteSpace(key))return null;
            foreach(string rule in config.Split(';')){int i=rule.IndexOf('=');if(i>0&&string.Equals(rule.Substring(0,i).Trim(),key.Trim(),StringComparison.OrdinalIgnoreCase))
                {string value=rule.Substring(i+1).Trim();if(value.Length>0)return value;}}
            return null;
        }
    }
}
