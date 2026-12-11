using System;
using System.Text.RegularExpressions;
using RadioChatter.Game;
namespace RadioChatter.Comms
{
    internal static class RadioLocation
    {
        internal static string Name(string display,string internalName)
        {
            string value=Clean(display);
            if(!Internal(value))return value;
            value=Clean(internalName);
            if(Internal(value))return null;
            return value;
        }
        private static bool Internal(string value)=>string.IsNullOrWhiteSpace(value)||value.Contains("_")||value.Contains("<")||Regex.IsMatch(value,@"^(?:small\s*airbase|airbase|island|airport)\s*\d",RegexOptions.IgnoreCase);
        private static string Clean(string value)
        {return string.IsNullOrWhiteSpace(value)?null:Regex.Replace(Regex.Replace(value,@"<[^>]*>",""),@"\s+"," ").Trim();}
        internal static string Relative(Snapshot snapshot,GPos position) => Relative(snapshot,position,false);
        internal static string ForRecording(Snapshot snapshot,GPos position) => Relative(snapshot,position,true);
        internal static string ForSupportRecording(Snapshot snapshot,GPos position,float nearDistance)
        {
            string location=ForRecording(snapshot,position);
            if(string.IsNullOrEmpty(location)||location.StartsWith("at "))return location;
            var points=snapshot.RadioLocations.Count>0?snapshot.RadioLocations:snapshot.FriendlyAirbases;
            float nearest=float.PositiveInfinity;
            foreach(var point in points)
                if(!point.IsCarrier&&!string.IsNullOrWhiteSpace(point.Name)&&point.Name!="unnamed airfield")nearest=Math.Min(nearest,GPos.Distance2D(position,point.Position));
            return NearPhrase(location,nearest,nearDistance);
        }
        internal static string NearPhrase(string location,float distance,float threshold)
        {return string.IsNullOrWhiteSpace(location)||location.StartsWith("at ")?location:distance<=Math.Max(0,threshold)?"just "+location:location;}
        private static string Relative(Snapshot snapshot,GPos position,bool omitRange)
        {
            var locations=snapshot.RadioLocations.Count>0?snapshot.RadioLocations:snapshot.FriendlyAirbases;
            float nearest=float.PositiveInfinity;AirbaseInfo chosen=default(AirbaseInfo);
            foreach(var point in locations)
            {
                if(point.IsCarrier||string.IsNullOrWhiteSpace(point.Name)||point.Name=="unnamed airfield")continue;
                float distance=GPos.Distance2D(position,point.Position);
                if(distance<nearest){nearest=distance;chosen=point;}
            }
            if(nearest>60000)return "";
            // CaptureRange can be mission-sized; do not treat a distant convoy as inside a base.
            float inside=Math.Max(100,Math.Min(chosen.RadiusM,750));
            if(nearest<=inside)return "at "+chosen.Name;
            string range=nearest<(snapshot.Units==UnitsSystem.Imperial?1852:1000)
                ?(snapshot.Units==UnitsSystem.Imperial?"less than one nautical mile":"less than one kilometer")
                :RadioText.FormatRange(nearest,snapshot.Units);
            string[] directions={"north","northeast","east","southeast","south","southwest","west","northwest"};
            int sector=((int)Math.Floor((GPos.Bearing(chosen.Position,position)+22.5f)/45f))%8;
            return (omitRange?"":range+" ")+directions[sector]+" of "+chosen.Name;
        }
    }
}
