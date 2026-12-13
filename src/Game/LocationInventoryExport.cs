using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
namespace RadioChatter.Game
{
    internal static class LocationInventoryExport
    {
        private static float _next;
        private static string _last;
        internal static void Tick(Snapshot s)
        {
            if(Time.unscaledTime<_next||s.RadioLocations.Count==0)return;_next=Time.unscaledTime+20;
            try
            {
                var mission=MissionManager.CurrentMission;
                string scenario=mission==null?"CurrentMission":mission.Name??"CurrentMission";
                var body=new StringBuilder("Scenario,InternalID,MapDisplayName,X,Z,CaptureRadiusM\r\n");
                foreach(var p in s.RadioLocations)body.Append(Csv(scenario)).Append(',').Append(Csv(p.InternalName)).Append(',').Append(Csv(p.Name)).Append(',')
                    .Append(p.Position.x.ToString("R",CultureInfo.InvariantCulture)).Append(',').Append(p.Position.z.ToString("R",CultureInfo.InvariantCulture)).Append(',')
                    .Append(p.RadiusM.ToString("R",CultureInfo.InvariantCulture)).Append("\r\n");
                string value=body.ToString();if(value==_last)return;
                string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OVERWATCH","Diagnostics");
                Directory.CreateDirectory(folder);
                string filename="Loaded-locations-"+Regex.Replace(scenario,@"[^A-Za-z0-9 _-]","_")+".csv";
                File.WriteAllText(Path.Combine(folder,filename),value,new UTF8Encoding(true));_last=value;
                Plugin.Log?.LogInfo("Effective radio locations exported: "+s.RadioLocations.Count+" for "+scenario);
            }
            catch(Exception ex){Plugin.Log?.LogWarning("Location inventory export postponed: "+ex.Message);}
        }
        private static string Csv(string s)=>"\""+(s??"").Replace("\"","\"\"")+"\"";
    }
}
