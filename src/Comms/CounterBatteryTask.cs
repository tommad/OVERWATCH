using System.Collections.Generic;
using RadioChatter.Game;
namespace RadioChatter.Comms{
 internal enum CounterBatteryPhase{None,Searching,Located,Complete,Cancelled}
 internal sealed class CounterBatteryTask{
  internal readonly CasBriefingSession Cas=new CasBriefingSession();
  private readonly HashSet<uint> _sources=new HashSet<uint>(),_destroyed=new HashSet<uint>();
  internal uint RequesterId{get;private set;}
  internal string RequesterCallsign{get;private set;}
  internal int Epoch{get;private set;}
  internal CounterBatteryPhase Phase{get;private set;}
  internal bool Active=>Phase==CounterBatteryPhase.Searching||Phase==CounterBatteryPhase.Located;
  internal bool RequesterLost,RequesterLossHeard,SearchHeard,FixHeard,CompletionQueued,CompletionHeard;
  internal float LastCompletionQueuedAt=float.NegativeInfinity;
  internal void AddSource(uint id){if(Active&&id!=0)_sources.Add(id);}
  internal int SourceCount=>_sources.Count;
  internal bool NeedsSearchArea{get{foreach(uint id in _sources){if(_destroyed.Contains(id))continue;bool located=false;foreach(var t in Cas.Targets)if(t.Id==id&&!t.Lost&&!t.Destroyed){located=true;break;}if(!located)return true;}return false;}}
  internal bool HasSearchArea;
  internal GPos SearchCenter;
  internal float SearchRadius;
  // Gameplay intelligence deliberately coarsens causal gun positions to a broad
  // fixed search zone. This is not a detected track and never follows hidden units.
  internal void EstablishSearchArea(Snapshot snapshot){
   if(!Active||HasSearchArea)return;
   var positions=new List<GPos>();double x=0,z=0;
   foreach(var u in snapshot.UnitLifecycles)
    if(_sources.Contains(u.Id)&&!u.IsFriendly&&!u.Disabled&&u.IsGroundVehicle&&
     !float.IsNaN(u.Position.x)&&!float.IsNaN(u.Position.z)&&!float.IsInfinity(u.Position.x)&&!float.IsInfinity(u.Position.z)){
     positions.Add(u.Position);x+=u.Position.x;z+=u.Position.z;
    }
   if(positions.Count==0)return;
   SearchCenter=new GPos((float)(System.Math.Floor(x/positions.Count/5000d)*5000d+2500d),0,
    (float)(System.Math.Floor(z/positions.Count/5000d)*5000d+2500d));
   SearchRadius=5000f;foreach(var p in positions)SearchRadius=System.Math.Max(SearchRadius,GPos.Distance2D(SearchCenter,p)+2500f);
   SearchRadius=(float)(System.Math.Ceiling(SearchRadius/1000d)*1000d);HasSearchArea=true;
  }
  internal bool Owns(uint id)=>id!=0&&id==RequesterId&&Active;
  internal void Begin(uint requester,string callsign,IEnumerable<uint> sources){
   Reset();RequesterId=requester;RequesterCallsign=callsign;foreach(uint id in sources)if(id!=0)_sources.Add(id);
   if(_sources.Count==0)return;Phase=CounterBatteryPhase.Searching;Cas.Begin();
  }
  internal void Destroyed(uint id){if(_sources.Contains(id)){_destroyed.Add(id);Cas.MarkDestroyed(id);}}
  internal void Observe(Snapshot snapshot){
   if(!Active)return;EstablishSearchArea(snapshot);
   // Only observed contacts establish positions. Full registry state is used for
   // positive destruction, never for an unseen gun's target coordinates.
   if(snapshot.HasUnitSnapshot)foreach(var u in snapshot.UnitLifecycles)if(_sources.Contains(u.Id)&&u.Disabled&&!u.IsFriendly)Destroyed(u.Id);
   Cas.Sync(snapshot,_sources);
   if(_destroyed.Count==_sources.Count){Phase=CounterBatteryPhase.Complete;return;}
   bool visible=false;foreach(var target in Cas.Targets)if(!target.Destroyed&&!target.Lost){visible=true;break;}
   Phase=visible?CounterBatteryPhase.Located:CounterBatteryPhase.Searching;
  }
  internal void Cancel(){Phase=CounterBatteryPhase.Cancelled;Epoch++;Cas.Reset();HasSearchArea=false;}
  internal void Reset(){Epoch++;Phase=CounterBatteryPhase.None;RequesterId=0;RequesterCallsign=null;_sources.Clear();_destroyed.Clear();Cas.Reset();HasSearchArea=false;RequesterLost=RequesterLossHeard=SearchHeard=FixHeard=CompletionQueued=CompletionHeard=false;}
 }
}
