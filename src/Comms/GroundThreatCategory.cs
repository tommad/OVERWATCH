using System.Text.RegularExpressions;
namespace RadioChatter.Comms
{
    internal static class GroundThreatCategory
    {
        internal static string FromRuntime(bool ground,bool aircraft,bool helicopter,string model,string code,string key)
        {
            if(aircraft)return helicopter?"helicopter":"aircraft";
            if(!ground)return null;
            string kind=FromDefinition(model,code,key);
            return kind=="tank"?"armor":kind=="armor"?"ground_armor":"ground_vehicles";
        }
        // Call only after the game's runtime type has established GroundVehicle.
        internal static string FromDefinition(string model,string code,string key)
        {
            string text=SpeechText.Normalize((model??"")+" "+(code??"")+" "+(key??""));
            if(Regex.IsMatch(text,@"\bmbt\d*\b"))return "tank";
            if(Regex.IsMatch(text,@"\b(?:ifv|apc|afv|mrap)\d*\b")||
                SpeechText.IndexOfWord(text,"armored")>=0||SpeechText.IndexOfWord(text,"armoured")>=0)return "armor";
            if(SpeechText.IndexOfWord(text,"fuel")>=0||SpeechText.IndexOfWord(text,"tanker")>=0)return "vehicles";
            if(Regex.IsMatch(text,@"\btank\d*\b"))return "tank";
            return "vehicles";
        }
        internal static string FromDescription(string description)
        {
            string text=SpeechText.Normalize(description);
            if(text=="enemy tank"||text.StartsWith("enemy tank "))return "armor"; // Legacy tank-specific key.
            if(text=="enemy armor"||text.StartsWith("enemy armor ")||text.StartsWith("enemy armored vehicle "))return "ground_armor";
            if(text!="enemy ground vehicle"&&!text.StartsWith("enemy ground vehicle "))return null;
            string kind=FromDefinition(text,null,null);
            return kind=="tank"?"armor":kind=="armor"?"ground_armor":"ground_vehicles";
        }
    }
}
