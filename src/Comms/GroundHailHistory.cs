using System;
using System.Collections.Generic;
namespace RadioChatter.Comms
{
    // Remember completed transmissions, not canceled or merely queued requests.
    internal sealed class GroundHailHistory
    {
        private readonly Dictionary<string,float> _heard=new Dictionary<string,float>();
        private float _lastSituationAt=float.NegativeInfinity;
        private int _epoch=-1,_stage,_losses;
        private string _threat;
        private static string Threat(string category)
        {return category=="armor"||category=="ground_armor"||category=="vehicle"||category=="ground_vehicles"?"ground":category??"unknown";}
        internal bool AllowsSituation(float now,int epoch,int stage,int losses,string threat)
        {
            if(epoch!=_epoch)return true;
            bool changed=stage>_stage||losses>_losses||Threat(threat)!=_threat;
            return now-_lastSituationAt>=(changed?30:120);
        }
        internal void HeardSituation(float now,int epoch,int stage,int losses,string threat)
        {_lastSituationAt=now;_epoch=epoch;_stage=stage;_losses=losses;_threat=Threat(threat);}
        private static string Key(string text)=>string.Join(" ",(text??"").ToLowerInvariant().Split((char[])null,StringSplitOptions.RemoveEmptyEntries));
        internal bool Allows(string text,float now)=>!_heard.TryGetValue(Key(text),out float at)||now-at>=300;
        internal void Heard(string text,float now)
        {
            string key=Key(text);if(key.Length==0)return;
            if(_heard.Count>=32&&!_heard.ContainsKey(key)){string oldest=null;float at=float.PositiveInfinity;foreach(var p in _heard)if(p.Value<at){at=p.Value;oldest=p.Key;}if(oldest!=null)_heard.Remove(oldest);}
            _heard[key]=now;
        }
    }
}
