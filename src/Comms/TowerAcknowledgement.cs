using System;
using System.Text.RegularExpressions;
namespace RadioChatter.Comms {
 internal enum TowerAcknowledgementResult {None,Accepted,WrongRunway}
 // Optional readbacks still acknowledge an instruction; they are not new requests.
 // Only this pilot's recently dispatched Tower instruction can establish context.
 internal sealed class TowerAcknowledgement {
  int _aircraft;float _until;string _callsign,_runway,_kind,_handoff;
  internal void Clear(){_kind=null;}
  internal void Observe(RadioEventType type,string text,int aircraft,string callsign,float now){
   if(type!=RadioEventType.TowerTakeoff&&type!=RadioEventType.TowerFinal&&type!=RadioEventType.TowerAirborne)return;
   if(!VoiceIntentParser.ContainsSpokenCallsign(text,callsign))return;
   string kind=Instruction(SpeechText.Normalize(text));if(kind==null)return;
   _aircraft=aircraft;_callsign=callsign;_until=now+90;_kind=kind;_runway=Runway(text);
   _handoff=kind=="handoff"?HandoffDestination(SpeechText.Normalize(text)):null;
  }
  internal static string Instruction(string n){
   if(Regex.IsMatch(n,@"\b(line up|lining up) and wait\b"))return "lineup";
   if(Regex.IsMatch(n,@"\b(clear(?:ed)?|good|go) (?:for |to )?(take ?off|departure|launch)\b"))return "takeoff";
   if(Regex.IsMatch(n,@"\bclear(?:ed)? (?:for |to )?(land|landing|recover|recovery)\b"))return "landing";
   if(Regex.IsMatch(n,@"\b(hold|holding) (short|position)\b"))return "hold";
   if(Regex.IsMatch(n,@"\b(contact|contacting|switch|switching)\b")&&Regex.IsMatch(n,@"\b(overwatch|command)\b"))return "handoff";
   return null;
  }
  internal TowerAcknowledgementResult Match(string text,int aircraft,string callsign,RadioNet net,float now,bool strictHandoff=false){
   if(_kind==null||aircraft!=_aircraft||now>_until||!string.Equals(callsign,_callsign,StringComparison.OrdinalIgnoreCase)||net!=RadioNet.Tower)return TowerAcknowledgementResult.None;
   string n=SpeechText.Normalize(text);
   if(text.Contains("?")||Regex.IsMatch(n,@"\b(request|requesting|ready|confirm|verify|repeat|say again|am i|are we|can|could|would|unable|negative|cancel|not|never|emergency|mayday)\b"))return TowerAcknowledgementResult.None;
   if(!VoiceIntentParser.ContainsSpokenCallsign(text,callsign)||Instruction(n)!=_kind)return TowerAcknowledgementResult.None;
   if(strictHandoff&&_kind=="handoff"&&(_handoff==null||!string.Equals(_handoff,HandoffDestination(n),StringComparison.Ordinal)))
    return TowerAcknowledgementResult.None;
   string runway=Runway(text);
   if(!string.IsNullOrEmpty(_runway)&&!string.IsNullOrEmpty(runway)&&_runway!=runway)return TowerAcknowledgementResult.WrongRunway;
   return TowerAcknowledgementResult.Accepted;
  }
  static string HandoffDestination(string n){
   var match=Regex.Match(n,@"\b(?:contact(?:ing)?|switch(?:ing)?(?: to)?) (.+?) (?:on|over to) (command|tower|local tower|tactical|air to air)\b");
   return match.Success?match.Groups[1].Value+" on "+match.Groups[2].Value.Replace("local tower","tower"):null;
  }
  static string Runway(string text){
   const string digit=@"(?:[0-9]{1,2}|zero|oh|one|two|three|tree|four|five|fife|six|seven|eight|nine|niner)";
   var m=Regex.Match(SpeechText.Normalize(text),@"\b(?:runway|rwy) ("+digit+@"(?: "+digit+@")?)(?: (left|right|center|centre|l|r|c))?\b");
   if(!m.Success)return null;
   string number=SpeechText.FoldForCompare(m.Groups[1].Value);if(number.Length==1)number="0"+number;
   string side=m.Groups[2].Value;return number+(side.Length>0?side.Substring(0,1):"");
  }
 }
}
