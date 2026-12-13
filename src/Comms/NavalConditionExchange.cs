using System;using System.Collections.Generic;using RadioChatter.Game;
namespace RadioChatter.Comms {
 internal interface INavalConditionSink {bool NavalConditionPackFor(string callsign);bool NavalConditionAudible{get;}}
 // Condition reports require native evidence. Health alone never invents a fire or leak.
 internal static class NavalConditionPolicy {
  internal static string Select(NavalShipFact f,float now){
   if(!f.ConditionKnown||now<f.ConditionAt||now-f.ConditionAt>2||f.Disabled||f.Destroyed)return null;
   bool exhausted=f.ControlCapacityKnown&&f.ControlCapacity<=0;
   if(exhausted&&f.Flooding&&f.BuoyancyFraction<.35f&&f.Damage>=.7f)return "desperate";
   if(exhausted&&f.Flooding&&f.BuoyancyFraction<.55f&&f.Damage>=.5f)return "critical";
   if(f.Flooding&&f.FloodWorsening&&f.BuoyancyFraction<.65f)return "urgent";
   if(f.Flooding&&f.BurningCompartments>=2)return "combined";
   if(f.FirePresent&&f.DamageControl&&now>=f.LastHit&&now-f.LastHit<=60)return "fire";
   if(f.Flooding)return "flood";
   // Readiness needs observed weapons employment after the hit, alongside active control.
   if(f.DamageControl&&f.Damage<.35f&&f.BuoyancyFraction>.8f&&f.FireAt>=f.LastHit&&now>=f.FireAt&&now-f.FireAt<=4&&now-f.LastHit<=60)return "control";
   return null;
  }
  internal static bool Emergency(string key)=>key=="urgent"||key=="critical"||key=="desperate";
 }
 internal sealed class NavalConditionExchange {
  sealed class State {internal string Candidate,Pending;internal float Since,Queued,RelayDue;internal int Cycle,Reply;internal bool CrewDone,OffNet,ReplyQueued,ExpediteQueued;internal readonly HashSet<string> Reported=new HashSet<string>();}
  readonly Dictionary<uint,State> _states=new Dictionary<uint,State>();int _generation;
  internal void Reset(){_generation++;_states.Clear();}
  internal void Tick(INavalCalloutSink sink,NavalSession ship,NavalShipFact fact,float now,Func<bool> alive){
   if(!NavalRoster.Supports(ship.Callsign)||!(sink is INavalConditionSink receiver)||!receiver.NavalConditionPackFor(ship.Callsign)||!alive())return;
   if(!_states.TryGetValue(ship.Id,out var s))_states[ship.Id]=s=new State();
   string selected=NavalConditionPolicy.Select(fact,now);
   if(s.Candidate!=selected){s.Candidate=selected;s.Since=now;}
   if(s.Pending!=null){
    string pending=s.Pending;int generation=_generation,cycle=s.Cycle;
    if(selected!=pending){s.Pending=null;s.CrewDone=s.ReplyQueued=false;return;}
    if(s.OffNet&&now>=s.RelayDue)s.CrewDone=true; // Ship still reports over TAC; the controller monitors it.
    if(now-s.Queued>30){s.Pending=null;s.CrewDone=s.ReplyQueued=false;return;}
    if(!s.CrewDone)return;
    bool expedite=NavalConditionPolicy.Emergency(pending)&&ship.Accepted;
    if(s.ReplyQueued&&s.ExpediteQueued!=expedite){s.ReplyQueued=false;s.Reply++;}
    if(s.ReplyQueued)return;
    string reply=expedite?"expedite":pending;
    int revision=s.Reply;
    Func<bool> valid=()=>generation==_generation&&s.Cycle==cycle&&s.Reply==revision&&s.Pending==pending&&alive()&&NavalConditionPolicy.Select(fact,fact.At)==pending&&(!NavalConditionPolicy.Emergency(pending)||ship.Accepted==expedite);
    if(sink.NavalSend(ship,"ow_condition_"+reply,expedite?RadioEventType.NavalReply:NavalConditionPolicy.Emergency(pending)?RadioEventType.NavalCoordination:RadioEventType.NavalIntercom,expedite?80:NavalConditionPolicy.Emergency(pending)?75:50,valid,()=>{if(!valid())return;s.Reported.Add(pending);s.Pending=null;s.CrewDone=s.ReplyQueued=false;},true)){
     s.ReplyQueued=true;s.ExpediteQueued=expedite;
     // Acceptance while a solicitation waits invalidates it; the next tick supplies expedite.
     s.Queued=now;
    }
    return;
   }
   if(selected==null||s.Reported.Contains(selected)||now-s.Since<3)return;
   string key=selected;int epoch=_generation,report=++s.Cycle;s.Pending=key;s.Queued=now;s.OffNet=!receiver.NavalConditionAudible;s.CrewDone=false;s.ReplyQueued=false;s.RelayDue=now+9;
   if(s.OffNet)return;
   if(!sink.NavalSend(ship,"condition_"+key,RadioEventType.NavalDamage,NavalConditionPolicy.Emergency(key)?85:60,()=>epoch==_generation&&s.Cycle==report&&s.Pending==key&&alive()&&NavalConditionPolicy.Select(fact,fact.At)==key,()=>{if(epoch==_generation&&s.Cycle==report&&s.Pending==key)s.CrewDone=true;}))s.Pending=null;
  }
 }
}
