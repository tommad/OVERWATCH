using System;
using System.Collections.Generic;
using System.Linq;
using Overwatch.Comms;
namespace Overwatch.Game {
 internal sealed class QuickRadioItem {
  internal string Key,Label,Reason,Target,Page;internal QuickRadioAction? Action;internal bool Enabled=true;
 }
 internal sealed class QuickRadioMenuModel {
  internal bool Open;internal int Selected,Mission,Aircraft,Offset;internal string Page="root",Notice;
  internal readonly List<QuickRadioItem> Items=new List<QuickRadioItem>(8);
  QuickRadioState _state;
  internal string Title=>Page=="root"?null:Page=="status"?"STATUS":Page=="requests"?"REQUESTS":Page=="missions"?"TASKING":Page=="vectors"?"VECTORS":Page=="radio"?"RADIO OPTIONS":Page=="tower"?"TOWER REQUESTS":Page=="takeoff"?"TAKEOFF TYPE":Page=="accept"?"ACCEPT ASSIST":"DECLINE ASSIST";
  string Parent=>Page=="takeoff"?"tower":Page=="missions"||Page=="vectors"||Page=="radio"?"requests":"root";
  internal void Close(){Open=false;Items.Clear();Notice=null;Page="root";Offset=0;Selected=0;_state=null;}
  internal void Show(QuickRadioState state){Close();if(state==null||!state.Valid)return;Open=true;Mission=state.Board.Mission;Aircraft=state.Board.Aircraft;Refresh(state);}
  internal void Move(int direction){if(!Open||Items.Count==0)return;Selected=Selected<0?(direction<0?Items.Count-1:0):(Selected+direction+Items.Count)%Items.Count;Notice=null;}
  void Add(string key,string label,QuickRadioAction? action=null,string page=null,string target=null){
   string reason=null;bool enabled=action==null||QuickRadioPolicy.Allowed(_state,action.Value,out reason);
   Items.Add(new QuickRadioItem{Key=key,Label=label,Action=action,Page=page,Target=target,Enabled=enabled,Reason=reason});
  }
  internal void Refresh(QuickRadioState state){
   if(!Open)return;if(!state.Valid||Mission!=state.Board.Mission||Aircraft!=state.Board.Aircraft){Close();return;}
   if(Page=="takeoff"&&state.DepartureChoice==null){Close();return;}
   if(state.DepartureChoice!=null && state.DepartureChoice!=_state?.DepartureChoice &&
      (Page=="root" || Page=="tower" || Page=="takeoff")){
    // A refresh can happen on the confirm frame. Never send a choice for a page the pilot hasn't seen.
    Selected=_state==null?0:-1;
    Page="takeoff";Offset=0;Notice=null;Items.Clear();
   }
   string previous=Selected>=0&&Selected<Items.Count?Items[Selected].Key:null;_state=state;Items.Clear();
   if(Page=="root"){
    Add("checkin","Check in",QuickRadioAction.CheckIn);Add("repeat","Repeat last",QuickRadioAction.Repeat);Add("accept","Accept assist",page:"accept");Add("decline","Decline assist",page:"decline");Add("status","Status",page:"status");Add("requests","Requests",page:"requests");Add("tower","Tower requests",page:"tower");Add("close","Close",page:"close");
   }else if(Page=="requests"){
    Add("picture","Request picture",QuickRadioAction.Picture);Add("missions","Request tasking",page:"missions");Add("vectors","Request vectors",page:"vectors");Add("brief","Repeat target brief",QuickRadioAction.TargetBrief);Add("cancel-task","Cancel current task",QuickRadioAction.CancelTask);Add("radio","Radio options",page:"radio");Add("back","Back",page:"root");
   }else if(Page=="missions"){
    Add("cas","Close air support",QuickRadioAction.CasTask);Add("cap","Combat air patrol",QuickRadioAction.CapTask);Add("sead","Suppress air defenses",QuickRadioAction.SeadTask);Add("strike","Strike",QuickRadioAction.StrikeTask);Add("maritime","Maritime strike",QuickRadioAction.MaritimeTask);Add("search","Search and destroy",QuickRadioAction.SearchTask);Add("back","Back",page:"requests");
   }else if(Page=="vectors"){
    Add("target","To target",QuickRadioAction.TargetVector);Add("support","To assigned assist",QuickRadioAction.SupportVector);Add("recovery","Nearest friendly field",QuickRadioAction.RecoveryVector);Add("back","Back",page:"requests");
   }else if(Page=="radio"){
    Add("check","Radio check",QuickRadioAction.RadioCheck);Add("quiet","Less routine traffic",QuickRadioAction.RadioQuiet);Add("resume","Resume normal traffic",QuickRadioAction.RadioResume);Add("back","Back",page:"requests");
   }else if(Page=="status"){
    Add("mayday","Declare Mayday",QuickRadioAction.Mayday);Add("cancel-mayday","Cancel Mayday",QuickRadioAction.CancelMayday);Add("rearm","Return for rearm",QuickRadioAction.RtbRearm);Add("fuel","Return for fuel",QuickRadioAction.RtbFuel);Add("damage","Return for repairs",QuickRadioAction.RtbDamage);Add("rtb","Return to base",QuickRadioAction.RtbRoutine);Add("back","Back",page:"root");
   }else if(Page=="tower"){
    Add("callsign","Request callsign",QuickRadioAction.Callsign);
    if(state.DepartureChoice!=null)Add("takeoff","Choose takeoff",page:"takeoff");
    else Add("departure","Request departure",QuickRadioAction.Departure);
    Add("approach","Request approach",QuickRadioAction.Approach);Add("landing","Request landing",QuickRadioAction.Landing);Add("sight","Field in sight",QuickRadioAction.FieldInSight);Add("vacated","Runway vacated",QuickRadioAction.RunwayVacated);Add("readback","Read back",QuickRadioAction.Readback);Add("back","Back",page:"root");
   }else if(Page=="takeoff"){
    Add("vertical","Vertical takeoff",QuickRadioAction.VerticalTakeoff);
    Add("conventional","Conventional takeoff",QuickRadioAction.ConventionalTakeoff);
    Add("back","Back",page:"tower");
   }else{
    var rows=state.Board.Rows.Where(QuickRadioPolicy.Assist).Where(x=>!x.Assigned&&!x.OtherOwner&&!x.Awaiting).ToArray();
    if(Offset>=rows.Length)Offset=0;
    foreach(var row in rows.Skip(Offset).Take(6))Add(row.Key,row.Callsign,Page=="accept"?QuickRadioAction.AcceptAssist:QuickRadioAction.DeclineAssist,target:row.Key);
    if(rows.Length>6)Add("more","More help calls",page:"more");
    Add("back","Back",page:"root");if(rows.Length==0)Notice="No available help calls.";
   }
   if(previous!=null){Selected=Items.FindIndex(x=>x.Key==previous);if(Selected<0)Notice="Radio options changed. Select an item again.";}else Selected=Math.Min(Selected,Items.Count-1);
  }
  internal bool Confirm(out QuickRadioRequest request){
   request=default;if(!Open||Selected<0||Selected>=Items.Count){Notice="Select an item first.";return false;}
   // The renderer uses the selected item's live reason. A cached notice can outlast a busy Tower.
   var item=Items[Selected];if(!item.Enabled){Notice=null;return false;}
   if(item.Page!=null){if(item.Page=="close"){Close();return false;}if(item.Page=="more")Offset+=6;else{Page=item.Page;Offset=0;}Selected=0;Items.Clear();Refresh(_state);return false;}
   request=new QuickRadioRequest{Mission=Mission,Aircraft=Aircraft,Target=item.Target,Action=item.Action.Value,
    DepartureChoice=Page=="takeoff"?_state.DepartureChoice:null};return true;
  }
  internal void Cancel(){if(Page=="root")Close();else{Page=Parent;Offset=0;Selected=0;Items.Clear();Refresh(_state);}}
 }
}
