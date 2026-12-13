using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using RadioChatter.Comms;
namespace RadioChatter.Game
{
    // Read-only production inventory. Never selects a runway or changes an airbase.
    internal static class RunwayRosterExport
    {
        private static float _next;
        private static string _signature;
        internal static void Tick()
        {
            if(Time.unscaledTime<_next)return;_next=Time.unscaledTime+30;
            if(!global::MissionManager.IsRunning)return;
            try
            {
                var bases=global::MissionManager.GetAllAirbase();if(bases==null)return;
                var rows=new List<string>();
                foreach(var pair in bases)
                {
                    var airbase=pair.Value;if(airbase==null||airbase.AttachedAirbase||airbase.runways==null)continue;
                    string name=RadioLocation.Name(airbase.SavedAirbase==null?null:airbase.SavedAirbase.DisplayName,airbase.name)??pair.Key;
                    for(int i=0;i<airbase.runways.Length;i++)
                    {
                        var runway=airbase.runways[i];if(runway==null)continue;
                        rows.Add(Csv(pair.Key)+","+Csv(name)+","+i+","+Csv(runway.GetName(false))+","+Csv(runway.GetName(true)));
                    }
                }
                if(rows.Count==0)return;rows.Sort(StringComparer.Ordinal);
                string body="AirbaseID,MapDisplayName,RunwayIndex,ForwardLabel,ReverseLabel\r\n"+string.Join("\r\n",rows)+"\r\n";
                if(body==_signature)return;
                string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OVERWATCH","Diagnostics");
                Directory.CreateDirectory(folder);
                // Retain inventories from each distinct loaded map rather than overwrite
                // Escalation when Terminal Control is opened later.
                string suffix;
                using(var hash=System.Security.Cryptography.SHA256.Create())suffix=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(body))).Replace("-", "").Substring(0,12);
                string path=Path.Combine(folder,"Loaded-runways-"+suffix+".csv");
                File.WriteAllText(path,body,new UTF8Encoding(true));_signature=body;
                Plugin.Log?.LogInfo("Runway roster exported: "+rows.Count+" entries to "+path+". Reverse labels are an inventory, not a clearance eligibility claim.");
            }
            catch(Exception ex){Plugin.Log?.LogWarning("Runway roster export postponed: "+ex.Message);}
        }
        private static string Csv(string s)=>"\""+(s??"").Replace("\"","\"\"")+"\"";
    }
}
