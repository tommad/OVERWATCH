using System.Collections.Generic;using RadioChatter.Comms;
namespace RadioChatter.Game {
 // Base communications are distinct from tower health: a missing/lost tower falls back to a smaller command-post relay.
 internal sealed class AirfieldRelayState {
  readonly Dictionary<int,RadioRelayInfo> _fields=new Dictionary<int,RadioRelayInfo>();
  readonly HashSet<int> _seen=new HashSet<int>();
  internal void Reset(){_fields.Clear();_seen.Clear();}
  internal void BeginFrame(){_seen.Clear();}
  internal void Observe(int fieldId,string name,bool friendly,bool fieldOperational,bool towerKnown,uint towerId,GPos position,bool towerOperational,List<RadioRelayInfo> output){
   _seen.Add(fieldId);
   bool towerWorking=towerKnown&&towerId!=0&&towerOperational;
   var relay=new RadioRelayInfo{Id=towerWorking?towerId:unchecked((uint)fieldId),AirbaseId=fieldId,
    Name=towerWorking?name:name+" CP",Airfield=true,CommandPost=!towerWorking,Friendly=friendly,
    Operational=fieldOperational,Position=position,HeightM=towerWorking?25:5};
   _fields[fieldId]=relay;output.Add(relay);
  }
  internal void EndFrame(List<RadioRelayInfo> output){
   // Explicitly retire a base that no longer exists in the authoritative roster.
   foreach(var pair in _fields)if(!_seen.Contains(pair.Key)){var relay=pair.Value;relay.Friendly=false;relay.Operational=false;output.Add(relay);}
  }
 }
 internal static class NativeAirfieldRadioRelays {
  static readonly AirfieldRelayState State=new AirfieldRelayState();static float _clock=-1;
  internal static void Begin(bool mission,float now){if(!mission||now<_clock)State.Reset();_clock=now;}
  internal static void Collect(Snapshot snapshot,global::FactionHQ localHq){
   if(localHq==null)return;var all=global::MissionManager.GetAllAirbase();if(all==null)return;
   State.BeginFrame();
   foreach(var pair in all){var field=pair.Value;if(field==null||field.AttachedAirbase)continue;
    var tower=NativeTowerIncidents.ResolveTower(field,out _);bool known=tower!=null;
    string name=RadioLocation.Name(field.SavedAirbase==null?null:field.SavedAirbase.DisplayName,field.name)??"Airfield";
    var center=field.center!=null?field.center:field.transform;
    State.Observe(field.GetInstanceID(),name,field.CurrentHQ==localHq,!field.disabled,known,known?GameAdapter.PersistentId(tower):0,GameAdapter.ToGPos(global::GlobalPositionExtensions.GlobalPosition(center)),known&&!tower.disabled&&tower.unitState!=global::Unit.UnitState.Destroyed,snapshot.RadioRelays);
   }
   State.EndFrame(snapshot.RadioRelays);
  }
 }
}
