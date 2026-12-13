using System;using System.Collections.Generic;
namespace RadioChatter.Comms {
 internal struct BrokenArrowFacts {
  internal int Objective;internal bool Friendly,Enabled,Inside,KnownBreach,UnderAttack;internal float Control;internal int Strength,Losses,Survivors;internal float? DefenderSince;
 }
 internal sealed class BrokenArrowEligibility {
  int _objective;float _defendingSince=float.NaN,_collapseSince=float.NaN,_lastDecline=-999,_previous=1;
  internal bool Observe(BrokenArrowFacts f,float now){
   if(f.Objective!=_objective){_objective=f.Objective;_defendingSince=_collapseSince=float.NaN;_lastDecline=-999;_previous=f.Control;}
   if(!f.Enabled||!f.Friendly||!f.Inside){_defendingSince=_collapseSince=float.NaN;_previous=f.Control;return false;}
   if(float.IsNaN(_defendingSince))_defendingSince=f.DefenderSince.HasValue?Math.Min(now,f.DefenderSince.Value):now;
   if(!float.IsNaN(f.Control)&&f.Control<_previous-.001f)_lastDecline=now;_previous=f.Control;
   bool collapsing=f.Control<=.65f&&f.KnownBreach&&f.UnderAttack&&f.Strength>=4&&f.Losses>=3&&f.Losses*5>=f.Strength*3&&f.Survivors>0&&now-_lastDecline<=30;
   if(!collapsing){_collapseSince=float.NaN;return false;}
   if(float.IsNaN(_collapseSince))_collapseSince=now;
   return now-_defendingSince>=30&&now-_collapseSince>=8;
  }
 }
 internal static class BrokenArrowDeclarationPolicy {
  internal static string Delivery(uint caller,int objective,int personalLosses,int localStrength,int localLosses){if(personalLosses>=2||localStrength>0&&localLosses*4>=localStrength*3)return "desperate";return personalLosses==0&&((caller^(uint)objective)&3)==0?"urgent":"desperate";}
 }
 internal sealed class BrokenArrowEmergency {
  internal int Objective,DefenderStrength,DefenderLosses;internal uint CallerId;internal string Caller,ObjectiveName,CallDelivery;internal RadioChatter.Game.GPos Position;
  internal float OpenedAt,CallHeardAt=-1,AckHeardAt=-1,ClearSince=-1;internal bool AcceptanceQueued,Accepted,Closed,Failed,CallQueued,AckQueued,Repeated,HonorQueued;
  internal readonly HashSet<uint> Targets=new HashSet<uint>(),Destroyed=new HashSet<uint>();
  internal readonly CasBriefingSession Cas=new CasBriefingSession();internal CasReport Report;
  internal bool AllConfirmedDown=>Targets.Count>0&&Destroyed.IsSupersetOf(Targets);
  internal void Track(uint id){if(id!=0)Targets.Add(id);}
  internal void Killed(uint id){if(Targets.Contains(id))Destroyed.Add(id);Cas.MarkDestroyed(id);}
  internal bool Observe(bool objectiveKnown,bool friendly,bool pressureCleared,float now){
   if(Closed||!objectiveKnown)return false;
   if(!friendly){Closed=Failed=true;return true;}
   if(AllConfirmedDown&&pressureCleared){if(ClearSince<0)ClearSince=now;if(now-ClearSince>=15){Closed=true;return true;}}
   else ClearSince=-1;
   return false;
  }
 }
}
