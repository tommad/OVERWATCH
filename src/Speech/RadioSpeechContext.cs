using System;using System.Collections.Generic;using System.Text.RegularExpressions;using RadioChatter.Game;using RadioChatter.Comms;
namespace RadioChatter.Speech {
 internal static class RadioSpeechContext {
  static int _aircraft;static float _at;static string[] _targets=new string[0];
  internal static void Set(Snapshot snapshot,List<string> targets){_aircraft=snapshot.Player.AircraftInstanceId;_at=snapshot.Time;_targets=targets.ToArray();}
  internal static IEnumerable<string> Targets(Snapshot snapshot){return snapshot!=null&&snapshot.InMission&&snapshot.Player.Valid&&snapshot.Player.AircraftInstanceId==_aircraft&&snapshot.Time>=_at&&snapshot.Time-_at<=5?_targets:new string[0];}
 }
 internal static class RadioTranscriptRecovery {
  // Limited lexical repairs, not a fuzzy intent guess. Raw recognition stays in the log/subtitles.
  internal static string Correct(string raw,string player,IEnumerable<string> openTargets,out string reason,bool allowFuzzyStem=true){
   string text=raw??"";reason=null;
   text=Regex.Replace(text,@"^\s*(?:uh|um|hey|okay|ok|alright)[\s,.:;-]+(?=(?:overwatch|over\s+watch|tower|awacs)\b)","",RegexOptions.IgnoreCase);
   text=Regex.Replace(text,@"^\s*(over\s+watch|overwash|over\s+wash|a\s+wacs|awax)\b","Overwatch",RegexOptions.IgnoreCase);
   text=Regex.Replace(text,@"\bs\s+e\s+a\s+d\b","SEAD",RegexOptions.IgnoreCase);
   text=Regex.Replace(text,@"\bc\s+a\s+s\b","CAS",RegexOptions.IgnoreCase);
   text=Regex.Replace(text,@"\bc\s+a\s+p\b","CAP",RegexOptions.IgnoreCase);
   text=Regex.Replace(text,@"\b(request(?:ing)?|need|give me|send me)\s+(a\s+|an\s+)?(?:seed|see ad|see a d)\b","$1 $2SEAD",RegexOptions.IgnoreCase);
   if(Regex.IsMatch(text,@"^\s*Overwatch\b",RegexOptions.IgnoreCase)&&VoiceIntentParser.ContainsSpokenCallsign(text,player)&&!Regex.IsMatch(text,@"\b(not|never|radio|status)\b",RegexOptions.IgnoreCase))
    text=Regex.Replace(text,@"\bcheck it in\b","checking in",RegexOptions.IgnoreCase);
   string echoed=CollapsePlayerStutter(text,player);
   if(echoed!=text){text=echoed;reason="configured player callsign stutter";}
   if(VoiceIntentParser.ContainsSpokenCallsign(text,player)&&(VoiceIntentParser.IsGroundSupportAcceptance(text)||VoiceIntentParser.IsGroundSupportDecline(text))){
    var words=Regex.Matches(text,@"[\p{L}\p{N}']+");
    if(words.Count>=12&&words.Count%2==0){int half=words.Count/2;bool same=true;for(int i=0;i<half;i++)if(!string.Equals(words[i].Value,words[i+half].Value,StringComparison.OrdinalIgnoreCase)){same=false;break;}
     if(same){text=text.Substring(0,words[half-1].Index+words[half-1].Length).Trim();reason="repeated support transmission";}
    }
   }
   if(!string.Equals(raw,text,StringComparison.Ordinal))reason=reason??"station/command pronunciation";
   if(!VoiceIntentParser.ContainsSpokenCallsign(text,player)||(!VoiceIntentParser.IsGroundSupportAcceptance(text)&&!VoiceIntentParser.IsGroundSupportDecline(text)))return text;
   string match=null,changed=null;int matches=0;var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(string target in openTargets??new string[0]){
    if(string.IsNullOrWhiteSpace(target)||!seen.Add(target))continue;string candidate=text;
    var pieces=target.Split(' ');if(pieces.Length!=2||!int.TryParse(pieces[1],out int number)||number<1||number>50)continue;string stem=pieces[0].ToLowerInvariant();string aliases=stem=="packhorse"?"pack horse":stem=="pathfinder"?"path finder":stem=="sentinel"?"sentinal":stem=="hunter"?"hundred":null;
    if(aliases!=null){string numbers="(?:"+Regex.Escape(pieces[1])+"|"+Regex.Escape(NumberSpeech.Natural(number))+")";candidate=Regex.Replace(candidate,@"^\s*"+aliases+@"\s+(?="+numbers+@"\b)",pieces[0]+" ",RegexOptions.IgnoreCase);}
    // Broader callsign repair still requires the number to match and a unique live
    // request. It cannot turn ordinary words or an uncertain response into an order.
    var head=Regex.Match(candidate,@"^\s*([a-z]+)(?:\s+([a-z]+))?",RegexOptions.IgnoreCase);
    if(allowFuzzyStem&&head.Success&&stem.Length>=6){
     foreach(int words in new[]{1,2}){
      string heard=head.Groups[1].Value.ToLowerInvariant()+(words==2?head.Groups[2].Value.ToLowerInvariant():"");
      if(words==2&&!head.Groups[2].Success)continue;
      int length=words==1?head.Groups[1].Length:head.Groups[2].Index+head.Groups[2].Length-head.Groups[1].Index;
      string proposed=candidate.Substring(0,head.Groups[1].Index)+pieces[0]+candidate.Substring(head.Groups[1].Index+length);
      int edits=Distance(heard,stem);
      if(heard.Length>=5&&heard[0]==stem[0]&&edits>0&&edits<=2&&edits/(double)Math.Max(heard.Length,stem.Length)<=.3&&VoiceIntentParser.ContainsSpokenCallsign(proposed,target)){candidate=proposed;break;}
     }
    }
    // Observed in the user's log: "Hunter one" becomes "101". Only recover a
    // leading address with explicit player self-ID and an actual open Hunter 1 call.
    if(target.Equals("Hunter 1",StringComparison.OrdinalIgnoreCase))candidate=Regex.Replace(candidate,@"^\s*101\b","Hunter 1",RegexOptions.IgnoreCase);
    if(candidate!=text&&VoiceIntentParser.ContainsSpokenCallsign(candidate,target)){if(match!=target){matches++;match=target;changed=candidate;}}
   }
   if(matches==1){reason="open support callsign: "+match;return changed;}return text;
  }
  static string CollapsePlayerStutter(string text,string player){
   var call=Regex.Match(player??"",@"^([A-Za-z][A-Za-z ]*?)\s+(\d+)[ -](\d+)$");
   if(!call.Success)return text;
   if(call.Groups[2].Value!=call.Groups[3].Value){
    if(!int.TryParse(call.Groups[2].Value,out int first)||!int.TryParse(call.Groups[3].Value,out int last)||first<1||first>64||last<1||last>64)return text;
    string a="(?:"+Regex.Escape(call.Groups[2].Value)+"|"+Regex.Escape(NumberSpeech.Natural(first))+")",b="(?:"+Regex.Escape(call.Groups[3].Value)+"|"+Regex.Escape(NumberSpeech.Natural(last))+")";
    return Regex.Replace(text,@"\b"+Regex.Escape(call.Groups[1].Value)+@"\s+"+a+@"(?:[\s,;:-]+"+a+@"){1,3}[\s,;:-]+"+b+@"(?=[\s,;:.-]+(?:inbound|request|requesting|ready|checking|check|holding|returning|unable|negative|outbound)\b)",player,RegexOptions.IgnoreCase);
   }
   if(!int.TryParse(call.Groups[2].Value,out int number)||number<1||number>64)return text;
   string spoken=Regex.Escape(NumberSpeech.Natural(number)),digit=Regex.Escape(call.Groups[2].Value),token="(?:"+digit+"|"+spoken+")";
   string pattern=@"\b"+Regex.Escape(call.Groups[1].Value)+@"\s+"+token+@"(?:[\s,;:-]+"+token+@"){2,5}(?=[\s,;:.-]+(?:inbound|request|requesting|ready|checking|check|holding|returning|unable|negative|outbound)\b)";
   return Regex.Replace(text,pattern,player,RegexOptions.IgnoreCase);
  }
  static int Distance(string a,string b){var prior=new int[b.Length+1];for(int j=0;j<=b.Length;j++)prior[j]=j;for(int i=1;i<=a.Length;i++){var row=new int[b.Length+1];row[0]=i;for(int j=1;j<=b.Length;j++)row[j]=Math.Min(Math.Min(row[j-1]+1,prior[j]+1),prior[j-1]+(a[i-1]==b[j-1]?0:1));prior=row;}return prior[b.Length];}
 }
}
