using System;using System.Collections.Generic;
namespace RadioChatter.Comms {
 internal struct NavalAmmoBucket {internal long Remaining,Capacity;internal bool Low=>Capacity>0&&Remaining*4<=Capacity;internal bool Ready=>Capacity==0||Remaining*4>=Capacity*3;}
 internal sealed class NavalAmmoSnapshot {
  internal float At;internal bool Known,Requested,Reloading;internal int Loadout;internal readonly NavalAmmoBucket[] Buckets=new NavalAmmoBucket[4];
  internal long Total{get{long n=0;foreach(var b in Buckets)n+=b.Remaining;return n;}}
  internal bool Fresh(float now)=>Known&&now>=At&&now-At<=2;
  internal int LowMask{get{int mask=0;for(int i=0;i<4;i++)if(Buckets[i].Low)mask|=1<<i;return mask;}}
 }
 internal interface INavalAmmoSink {bool NavalAmmoPackFor(string callsign);bool NavalAmmoAudible(bool command);}
 internal sealed class NavalAmmoMemory {
  internal int Loadout,Episode,ShortageMask;internal bool Initialized,HadReport;internal readonly bool[] HadStock=new bool[4];internal readonly long[] Minimum=new long[4];internal readonly HashSet<string> Reported=new HashSet<string>();
  internal void Observe(NavalAmmoSnapshot a){
   if(!Initialized||Loadout!=a.Loadout){Initialized=true;Loadout=a.Loadout;Episode++;ShortageMask=0;HadReport=false;Reported.Clear();Array.Clear(HadStock,0,4);for(int i=0;i<4;i++)Minimum[i]=a.Buckets[i].Remaining;}
   for(int i=0;i<4;i++){HadStock[i]|=a.Buckets[i].Remaining>0;if(HadReport)Minimum[i]=Math.Min(Minimum[i],a.Buckets[i].Remaining);}
  }
  internal bool Recovered(NavalAmmoSnapshot a){if(!HadReport||ShortageMask==0)return false;bool increase=false;for(int i=0;i<4;i++)if((ShortageMask&(1<<i))!=0){if(!a.Buckets[i].Ready)return false;increase|=a.Buckets[i].Remaining>Minimum[i];}return increase&&a.Total>0;}
  internal string Select(NavalAmmoSnapshot a,float now){
   if(!a.Fresh(now)||!Initialized||a.Loadout!=Loadout)return null;
   if(Recovered(a))return "replenished";
   if(a.Requested){
    bool any=false;foreach(bool had in HadStock)any|=had;
    if(a.Total==0&&any&&!Reported.Contains("all_expended"))return "all_expended";
    if(a.Buckets[1].Capacity>0&&a.Buckets[1].Remaining==0&&HadStock[1]&&!Reported.Contains("sam_expended"))return "sam_expended";
    if(a.Buckets[2].Capacity>0&&a.Buckets[2].Remaining==0&&HadStock[2]&&!Reported.Contains("surface_expended"))return "surface_expended";
    if(a.Total>0&&a.LowMask!=0&&!Reported.Contains("resupply_request"))return "resupply_request";
   }
   if(a.Buckets[0].Remaining>0&&a.Buckets[0].Low&&!Reported.Contains("gun_low"))return "gun_low";
   return null;
  }
  internal void Report(string key,NavalAmmoSnapshot a){
   if(key=="replenished"){Episode++;Reported.Clear();HadReport=false;ShortageMask=0;for(int i=0;i<4;i++)Minimum[i]=a.Buckets[i].Remaining;return;}
   Reported.Add(key);HadReport=true;ShortageMask|=a.LowMask;for(int i=0;i<4;i++)Minimum[i]=a.Buckets[i].Remaining;
   if(key=="all_expended"){Reported.Add("gun_low");Reported.Add("sam_expended");Reported.Add("surface_expended");Reported.Add("resupply_request");}
   else if(key=="sam_expended"||key=="surface_expended")Reported.Add("resupply_request");
  }
 }
 internal sealed class NavalAmmoExchange {
  sealed class State {internal readonly NavalAmmoMemory Memory=new NavalAmmoMemory();internal string Candidate,Pending;internal float Since,Queued,RelayDue,LastReport=float.NegativeInfinity;internal int Token,Episode;internal bool CrewDone,AckQueued,OffNet;}
  readonly Dictionary<uint,State> _states=new Dictionary<uint,State>();int _generation;
  internal void Reset(){_generation++;_states.Clear();}
  internal static bool Command(string key)=>key!="gun_low"&&key!="replenished";
  internal void Tick(INavalCalloutSink sink,NavalSession ship,NavalShipFact fact,float now,Func<bool> alive){
   if(!NavalResupplyPolicy.CallerEligible(ship.Callsign)){if(_states.TryGetValue(ship.Id,out var removed)){removed.Token++;_states.Remove(ship.Id);}return;}
   if(!(sink is INavalAmmoSink receiver)||!receiver.NavalAmmoPackFor(ship.Callsign)||!alive())return;
   var a=fact.Ammunition;if(a==null||!a.Fresh(now)){if(_states.TryGetValue(ship.Id,out var stale)){stale.Pending=null;stale.Candidate=null;stale.Token++;}return;}
   if(!_states.TryGetValue(ship.Id,out var s))_states[ship.Id]=s=new State();s.Memory.Observe(a);string selected=s.Memory.Select(a,now);
   if(selected!=s.Candidate){s.Candidate=selected;s.Since=now;}
   if(s.Pending!=null){
    string key=s.Pending;int generation=_generation,token=s.Token,episode=s.Episode;
    if(s.Memory.Episode!=episode||s.Memory.Select(a,now)!=key||now-s.Queued>30){s.Pending=null;s.AckQueued=s.CrewDone=false;s.Token++;return;}
    if(s.OffNet&&now>=s.RelayDue)s.CrewDone=true;
    if(!s.CrewDone)return;
    Func<bool> valid=()=>generation==_generation&&s.Token==token&&s.Pending==key&&s.Memory.Episode==episode&&alive()&&fact.Ammunition!=null&&fact.Ammunition.Fresh(fact.At)&&s.Memory.Select(fact.Ammunition,fact.At)==key;
    Action complete=()=>{if(!valid())return;s.Memory.Report(key,fact.Ammunition);s.LastReport=fact.At;s.Pending=null;s.AckQueued=s.CrewDone=false;};
    if(!Command(key)){complete();return;}
    if(!s.AckQueued&&sink.NavalSend(ship,"ammo_ow_resupply_ack",RadioEventType.NavalIntercom,45,valid,complete,true))s.AckQueued=true;
    return;
   }
   if(selected==null||now-s.Since<3||selected!="replenished"&&now-s.LastReport<30)return;
   string report=selected;int epoch=_generation,receipt=++s.Token;s.Pending=report;s.Queued=now;s.Episode=s.Memory.Episode;s.OffNet=!receiver.NavalAmmoAudible(Command(report));s.CrewDone=s.AckQueued=false;s.RelayDue=now+9;
   if(s.OffNet)return;
   Func<bool> eligible=()=>epoch==_generation&&s.Token==receipt&&s.Pending==report&&alive()&&fact.Ammunition!=null&&fact.Ammunition.Fresh(fact.At)&&s.Memory.Select(fact.Ammunition,fact.At)==report;
   if(!sink.NavalSend(ship,"ammo_"+report,Command(report)?RadioEventType.NavalCoordination:RadioEventType.NavalIntercom,Command(report)?40:10,eligible,()=>{if(eligible())s.CrewDone=true;}))s.Pending=null;
  }
 }
}
