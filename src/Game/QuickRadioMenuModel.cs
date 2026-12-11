using System;
using System.Collections.Generic;
using System.Linq;
using RadioChatter.Comms;
namespace RadioChatter.Game {
 internal sealed class QuickRadioItem {
  internal string Key,Label,Reason,Target,Page;internal QuickRadioAction? Action;internal bool Enabled=true;
 }
 internal sealed class QuickRadioMenuModel {
  internal bool Open;internal int Selected,Mission,Aircraft,Offset;internal string Page="root",Notice;
  internal readonly List<QuickRadioItem> Items=new List<QuickRadioItem>(8);
  QuickRadioState _state;
  internal void Close(){Open=false;Items.Clear();Notice=null;Page="root";Offset=0;Selected=0;}
  internal void Show(QuickRadioState state){Close();if(state==null||!state.Valid)return;Open=true;Mission=state.Board.Mission;Aircraft=state.Board.Aircraft;Refresh(state);}
  internal void Move(int direction){if(!Open||Items.Count==0)return;Selected=Selected<0?(direction<0?Items.Count-1:0):(Selected+direction+Items.Count)%Items.Count;Notice=null;}
  void Add(string key,string label,QuickRadioAction? action=null,string page=null,string target=null){
   string reason=null;bool enabled=action==null||QuickRadioPolicy.Allowed(_state,action.Value,out reason);
   Items.Add(new QuickRadioItem{Key=key,Label=label,Action=action,Page=page,Target=target,Enabled=enabled,Reason=reason});
  }
  internal void Refresh(QuickRadioState state){
   if(!Open)return;if(!state.Valid||Mission!=state.Board.Mission||Aircraft!=state.Board.Aircraft){Close();return;}
   string previous=Selected>=0&&Selected<Items.Count?Items[Selected].Key:null;_state=state;Items.Clear();
   if(Page=="root"){
    Add("checkin","Check in",QuickRadioAction.CheckIn);Add("repeat","Repeat last",QuickRadioAction.Repeat);Add("accept","Accept assist",page:"accept");Add("decline","Decline assist",page:"decline");Add("tower","Tower requests",page:"tower");Add("close","Close",page:"close");
   }else if(Page=="tower"){
    Add("callsign","Request callsign",QuickRadioAction.Callsign);Add("departure","Request departure",QuickRadioAction.Departure);Add("approach","Request approach",QuickRadioAction.Approach);Add("landing","Request landing",QuickRadioAction.Landing);Add("sight","Field in sight",QuickRadioAction.FieldInSight);Add("vacated","Runway vacated",QuickRadioAction.RunwayVacated);Add("readback","Read back",QuickRadioAction.Readback);Add("back","Back",page:"root");
   }else{
    var rows=state.Board.Rows.Where(QuickRadioPolicy.Assist).Where(x=>!x.Assigned&&!x.OtherOwner&&!x.Awaiting).ToArray();
    if(Offset>=rows.Length)Offset=0;
    foreach(var row in rows.Skip(Offset).Take(6))Add(row.Key,row.Callsign,Page=="accept"?QuickRadioAction.AcceptAssist:QuickRadioAction.DeclineAssist,target:row.Key);
    if(rows.Length>6)Add("more","More help calls",page:"more");
    Add("back","Back",page:"root");if(rows.Length==0)Notice="No available help calls.";
   }
   if(previous!=null){Selected=Items.FindIndex(x=>x.Key==previous);if(Selected<0)Notice="The help call changed. Select an item again.";}else Selected=Math.Min(Selected,Items.Count-1);
  }
  internal bool Confirm(out QuickRadioRequest request){
   request=default;if(!Open||Selected<0||Selected>=Items.Count){Notice="Select an item first.";return false;}
   var item=Items[Selected];if(!item.Enabled){Notice=item.Reason;return false;}
   if(item.Page!=null){if(item.Page=="close"){Close();return false;}if(item.Page=="more")Offset+=6;else{Page=item.Page;Offset=0;}Selected=0;Items.Clear();Refresh(_state);return false;}
   request=new QuickRadioRequest{Mission=Mission,Aircraft=Aircraft,Target=item.Target,Action=item.Action.Value};return true;
  }
  internal void Cancel(){if(Page=="root")Close();else{Page="root";Offset=0;Selected=0;Items.Clear();Refresh(_state);}}
 }
}
