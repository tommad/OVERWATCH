using System;
namespace RadioChatter.Comms {
 internal static class TowerRadioNames {
  static readonly string[,] Names={
   {"Maris Airport","Maris Tower"},{"North Boscali Airbase","North Boscali Tower"},
   {"South Boscali General Aviation","South Boscali Tower"},{"Vigil Cay Naval Airbase","Vigil Tower"},
   {"Agrapol Airbase","Agrapol Tower"},{"Sandrift Airbase","Sandrift Tower"},
   {"K92 Highway Strip","Kilo Niner Two Control"},{"Dustbowl Highway Strip","Dustbowl Control"},
   {"Feldspar International Airport","Feldspar Tower"},{"Ashwood Auxiliary Airstrip","Ashwood Auxiliary Tower"},
   {"Opal Airport","Opal Tower"},{"Bifurca Airport","Bifurca Tower"},{"Hogshead Airbase","Hogshead Tower"},
   {"Cliffline Airbase","Cliffline Tower"},{"Harmony Sands Airstrip","Harmony Sands Tower"},
   {"Ashwood Airbase","Ashwood Tower"},{"Broken Atoll Airbase","Broken Atoll Tower"},
   {"Maris Heliport","Maris Heliport Control"},{"The Farm","Farm Control"}
  };
  static readonly string[] ControlAliases={"kilo nine two control","kilo ninety two control","kilo 92 control","k niner two control","k nine two control","k ninety two control","k92 control"};
  internal static string Spoken(string station){
   if(station!=null&&station.StartsWith(TowerAirspacePolicy.Prefix,StringComparison.Ordinal))return TowerAirspacePolicy.ApproachName(TowerAirspacePolicy.BaseName(station));
   for(int i=0;i<Names.GetLength(0);i++)if(string.Equals(station,Names[i,0],StringComparison.OrdinalIgnoreCase))return Names[i,1];
   string name=station?.Trim();if(string.IsNullOrEmpty(name))return "Tower";
   return name.EndsWith("tower",StringComparison.OrdinalIgnoreCase)||name.EndsWith("control",StringComparison.OrdinalIgnoreCase)?name:name+" Tower";
  }
  internal static bool Mentions(string text,string station){
   string value=SpeechText.Normalize(text);
   if(SpeechText.IndexOfWord(value,SpeechText.Normalize(station))>=0||SpeechText.IndexOfWord(value,SpeechText.Normalize(Spoken(station)))>=0)return true;
   string shortName=SpeechText.Normalize(Spoken(station));
   foreach(string suffix in new[]{" tower"," control"})if(shortName.EndsWith(suffix,StringComparison.Ordinal))shortName=shortName.Substring(0,shortName.Length-suffix.Length);
   if(shortName.Length>2&&SpeechText.IndexOfWord(value,shortName)>=0)return true;
   if(station=="K92 Highway Strip")foreach(string alias in ControlAliases)if(SpeechText.IndexOfWord(value,alias)>=0)return true;
   if(station=="K92 Highway Strip"&&(SpeechText.IndexOfWord(value,"k92")>=0||SpeechText.IndexOfWord(value,"kilo niner two")>=0))return true;
   return false;
  }
  static int Prefix(string[] words,string phrase){var parts=SpeechText.Normalize(phrase).Split(' ');if(words.Length<parts.Length)return 0;for(int i=0;i<parts.Length;i++)if(words[i]!=parts[i])return 0;return parts.Length;}
  internal static string SpeakerInOpening(string opening){
   string value=SpeechText.Normalize(opening),selected=null;int position=int.MaxValue;
   for(int i=0;i<Names.GetLength(0);i++)foreach(string name in new[]{Names[i,1],TowerAirspacePolicy.ApproachName(Names[i,0])}){
    int at=SpeechText.IndexOfWord(value,SpeechText.Normalize(name));if(at>=0&&at<position){position=at;selected=name;}
   }return selected;
  }
  internal static int LeadingWordCount(string[] words){
   for(int i=0;i<Names.GetLength(0);i++){int count=Prefix(words,Names[i,1]);if(count>0)return count;count=Prefix(words,TowerAirspacePolicy.ApproachName(Names[i,0]));if(count>0)return count;}
   foreach(string alias in ControlAliases){int count=Prefix(words,alias);if(count>0)return count;}return 0;
  }
 }
}
