using System;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Overwatch.Comms;
namespace Overwatch.Game {
 // The host observes native queues and aircraft. A client supplies only a
 // requested field/runway; it cannot supply occupancy, priority or a clearance.
 internal static class NativeTowerTraffic {
  sealed class Entry {internal uint Owner;internal Aircraft Aircraft;internal Airbase Base;internal Airbase.Runway Runway;internal bool Arrival,AddedDeparture,AddedLanding,LineUpGranted,Occupied,NearDeparture;internal float Seen;internal long Order;}
  static long _order;
  static readonly FieldInfo Departures=typeof(Airbase.Runway).GetField("takeoffQueue",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
  static readonly FieldInfo Crossings=typeof(Airbase.Runway).GetField("crossingRunways",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
  static readonly FieldInfo Direction=typeof(Airbase.Runway).GetField("CurrentlyOperatingReversed",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
  static readonly Dictionary<uint,Entry> Entries=new Dictionary<uint,Entry>();
  static readonly TowerRunwayReservations Reservations=new TowerRunwayReservations();
  static Queue<Aircraft> Takeoff(Airbase.Runway r)=>Departures?.GetValue(r) as Queue<Aircraft>;
  static string Key(Airbase.Runway r)=>r.airbase.GetInstanceID()+"/"+r.index;
  static bool Alive(Aircraft a)=>a!=null&&!a.disabled&&a.unitState!=Unit.UnitState.Destroyed&&!a.HasEjected();
  static bool Grounded(Aircraft a)=>a.IsLanded()||GameAdapter.HasWeightOnWheels(a)||(a.gearDeployed&&a.radarAlt<2&&a.speed<45);
  static string Name(Airbase b)=>InvernoAirfield.Name(b);
  static void RemoveDeparture(Entry e){
   if(!e.AddedDeparture)return;
   var q=Takeoff(e.Runway);
   if(q==null)return;
   var kept=q.Where(a=>a!=e.Aircraft).ToArray();
   q.Clear();foreach(var a in kept)q.Enqueue(a);
   e.AddedDeparture=false;
  }
  internal static void Release(uint owner){
   Reservations.Release(owner);if(!Entries.TryGetValue(owner,out var e))return;Entries.Remove(owner);
   if(e.Runway==null)return;
   // Remove only membership inserted by this module. Keep the native AI order.
   RemoveDeparture(e);
   if(e.AddedLanding)e.Runway.DeregisterLanding(e.Aircraft);
  }
  internal static void Reset(){foreach(uint owner in Entries.Keys.ToArray())Release(owner);Reservations.Reset();}
  internal static void Tick(float now,Func<uint,bool> connected){
   foreach(var e in Entries.Values.ToArray())if(now<e.Seen||now-e.Seen>8||!Alive(e.Aircraft)||e.Base==null||e.Base.disabled||!connected(e.Owner))Release(e.Owner);
   Reservations.Expire(now);
  }
  internal static TowerTrafficAdvice Query(uint owner,TowerTrafficRequest request,float now){
   var answer=new TowerTrafficAdvice{Sequence=request.Sequence,Aircraft=request.Aircraft,ReceivedAt=now};
   if(request.Release){Release(owner);return answer;}
   if(owner==0||request.Aircraft==0||request.Runway<0||Departures==null||Crossings==null||Direction==null||UnitRegistry.allUnits==null||!GameManager.GetLocalHQ(out var hq)||hq==null)return answer;
   Aircraft aircraft=null;
   foreach(var unit in UnitRegistry.allUnits)if(unit is Aircraft a&&Alive(a)&&GameAdapter.PersistentId(a)==request.Aircraft){
    bool local=GameManager.gameState!=GameState.Multiplayer&&GameManager.GetLocalAircraft(out Aircraft own)&&own==a;
    if(!local&&(a.Player==null||a.Player.PlayerRef.PlayerId!=owner))return answer;aircraft=a;break;
   }
   if(aircraft==null)return answer;
   Airbase field=null;var all=MissionManager.GetAllAirbase();if(all==null)return answer;
   foreach(var pair in all){var b=pair.Value;if(b==null||b.AttachedAirbase||b.disabled||b.CurrentHQ!=hq||!string.Equals(Name(b),request.Field,StringComparison.Ordinal))continue;if(field!=null)return answer;field=b;}
   if(field==null||field.runways==null||request.Runway>=field.runways.Length||Vector3.Distance(aircraft.transform.position,(field.center!=null?field.center:field.transform).position)>35000)return answer;
   if(NativeTowerIncidents.Stations.TryGetValue(field.GetInstanceID(),out var tower)&&tower.Known&&tower.Offline){Release(owner);return answer;}
   var runway=field.runways[request.Runway];
   if(runway==null||runway.Start==null||runway.End==null||(bool)Direction.GetValue(runway)!=request.Reversed||request.Arrival&&!runway.Landing||!request.Arrival&&!runway.Takeoff||!GameAdapter.NativeRunwaySuitable(aircraft,runway,request.Arrival))return answer;
   bool grounded=Grounded(aircraft);
   if(grounded==request.Arrival){Release(owner);return answer;}
   var queue=Takeoff(runway);
   var crossing=Crossings.GetValue(runway) as IEnumerable<Airbase.Runway>;
   if(queue==null||crossing==null)return answer;
   if(!Entries.TryGetValue(owner,out var entry)||entry.Aircraft!=aircraft||entry.Runway!=runway||entry.Arrival!=request.Arrival){
    Release(owner);Entries[owner]=entry=new Entry{Owner=owner,Aircraft=aircraft,Base=field,Runway=runway,Arrival=request.Arrival,Order=++_order};
   }
   entry.Seen=now;
   // Register an arrival with the native AI only inside the actual approach
   // area. A check-in 30 km away must not close a runway to all departures.
   float distance=Vector3.Distance(aircraft.transform.position,request.Reversed?runway.End.position:runway.Start.position);
   if(request.Arrival&&distance<10000&&!runway.GetLandingList().Contains(aircraft)){runway.RegisterLanding(aircraft);entry.AddedLanding=true;}
   else if(request.Arrival&&distance>=12000&&entry.AddedLanding){runway.DeregisterLanding(aircraft);entry.AddedLanding=false;}
   bool ownOnRunway=runway.AircraftOnRunway(aircraft);
   entry.NearDeparture=!request.Arrival&&(distance<800||ownOnRunway);
   if(!request.Arrival&&!entry.NearDeparture){
    // Taxiing away must not leave our native queue entry blocking the strip.
    entry.LineUpGranted=false;
    RemoveDeparture(entry);
   }
   var ordered=(request.Arrival?runway.GetLandingList().Where(Alive):queue.Where(Alive)).Distinct().ToList();
   // Preserve the native queue. Rank only our additional tickets by readiness
   // so a distant apron request cannot indefinitely block a pilot at the line.
   foreach(var waiting in Entries.Values.Where(x=>x.Runway==runway&&x.Arrival==request.Arrival&&Alive(x.Aircraft))
     .OrderByDescending(x=>x.NearDeparture).ThenBy(x=>x.Order))
    if(!ordered.Contains(waiting.Aircraft))ordered.Add(waiting.Aircraft);
   if(entry.Occupied&&!ownOnRunway)entry.LineUpGranted=false;
   entry.Occupied=ownOnRunway;
   // Preserve an authorized aircraft's physical runway occupancy. A later
   // native ticket cannot send it back to hold short. This grants no takeoff
   // permission: approaching traffic and occupancy are still checked below.
   if(TowerDepartureOccupancyPolicy.KeepsFirst(request.Arrival,entry.LineUpGranted,ownOnRunway)){
    ordered.Remove(aircraft);ordered.Insert(0,aircraft);
   }
   int at=ordered.IndexOf(aircraft);answer.Position=at+1;
   if(at>0)answer.AheadSlot=PlayerCallsignRoster.SlotFor(MultiplayerRadio.CallsignForPlayer(ordered[at-1].Player));
   var protectedRunways=crossing.Concat(new Airbase.Runway[]{runway}).Where(x=>x!=null).Distinct().ToArray();
   bool Other(Aircraft a)=>a!=aircraft&&Alive(a);
   bool blocked=false;
   if(!request.Arrival&&!ownOnRunway&&runway.GetLandingList().Any(Other)){
    blocked=true;answer.Blocker="inbound traffic";
   }
   foreach(var strip in protectedRunways){
    foreach(var unit in UnitRegistry.allUnits){if(!(unit is Aircraft other)||other==aircraft||!Alive(other))continue;
     if(strip.AircraftOnRunway(other)){answer.Blocker=strip==runway?"runway occupied":"crossing occupied";blocked=true;break;}
     // An arrival queued behind this one is not itself runway occupancy.
     if(!request.Arrival&&other.gearDeployed&&strip.AircraftOnApproach(other,8000,true)){answer.Blocker="other traffic on final";blocked=true;break;}
    }
    if(blocked)break;
    // The aircraft can have a native ticket on a crossing strip too.
    // Keep that ticket intact and still respect every other aircraft.
    if(strip!=runway&&(strip.GetLandingList().Any(Other)||Takeoff(strip)?.Any(Other)==true)){
     answer.Blocker="crossing queue";blocked=true;break;
    }
   }
   answer.Known=true;answer.Conflict=blocked;
   if(answer.Position!=1||blocked){
    if(!ownOnRunway)RemoveDeparture(entry);
    Reservations.Release(owner);return answer;
   }
   // A remote inbound gets a position, not an exclusive reservation.
   // Native approach queues and physical occupancy still protect traffic.
   bool inRange=request.Arrival?distance<8000:entry.NearDeparture;
   if(!inRange){Reservations.Release(owner);return answer;}
   if(!Reservations.Reserve(owner,Key(runway),protectedRunways.Select(Key),now)){answer.Blocker="intersecting reservation";answer.Conflict=true;return answer;}
   // An aircraft requesting clearance from its parking spot is a tower ticket,
   // not yet a native runway occupant. Register only the first aircraft near
   // the strip; early apron requests must not block native AI arrivals.
   if(!request.Arrival&&!queue.Contains(aircraft)){runway.QueueTakeoff(aircraft);entry.AddedDeparture=true;}
   if(request.Arrival)answer.Land=true;
   else {
    answer.LineUp=true;entry.LineUpGranted=true;
    var direction=runway.GetDirection(request.Reversed);
    answer.Takeoff=runway.AircraftOnRunway(aircraft)&&distance<Math.Max(100,runway.Length*.25f)&&Vector3.Dot(aircraft.transform.forward,direction.normalized)>.94f;
   }
   return answer;
  }
 }
}
