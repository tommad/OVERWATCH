using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
namespace RadioChatter.Game
{
    internal static class AircraftRosterExport
    {
        private static float _next;
        private static string _signature;
        private static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OVERWATCH","Diagnostics");
        internal static void Tick()
        {
            if(Time.unscaledTime<_next)return;_next=Time.unscaledTime+30;
            try
            {
                var encyclopedia=Encyclopedia.i;if(encyclopedia==null)return;
                var rows=new SortedDictionary<string,string>(StringComparer.Ordinal);
                foreach(var definition in encyclopedia.GetAircraftAndVehicles())
                {
                    if(!(definition is AircraftDefinition))continue;
                    var prefab=definition.unitPrefab;var aircraft=prefab==null?null:prefab.GetComponent<Aircraft>();
                    var info=new UnitLifecycleInfo{IsAircraft=true,ModelName=definition.unitName,TypeCode=definition.code,DefinitionKey=definition.jsonKey,
                        LengthM=definition.length,AntiAir=definition.roleIdentity.antiAir,AntiSurface=definition.roleIdentity.antiSurface,
                        IsHelicopter=aircraft!=null&&aircraft.GetComponentInChildren<SwashRotor>(true)!=null,
                        IsCargoAircraft=aircraft!=null&&aircraft.GetComponentInChildren<CargoDeploymentSystem>(true)!=null,
                        HasRadarPayload=GameAdapter.HasRadarPayload(aircraft)};
                    string role=CallsignRoster.Role(info);
                    string pool=role=="excluded"?"EXCLUDED":CallsignRoster.Override(info,Plugin.Cfg?.CallsignTypeOverrides.Value)??CallsignRoster.Pool(role,Plugin.Cfg?.CallsignRolePools.Value);
                    rows[definition.jsonKey??definition.unitName]=Csv(definition.jsonKey)+","+Csv(definition.code)+","+Csv(definition.unitName)+","+Csv(role)+","+Csv(pool);
                }
                if(rows.Count==0)return;
                string body="DefinitionKey,TypeCode,Aircraft,DetectedRole,CurrentCallsignPool\r\n"+string.Join("\r\n",rows.Values)+"\r\n";
                if(body==_signature)return;
                Directory.CreateDirectory(Folder);string path=Path.Combine(Folder,"Loaded-aircraft-inventory.csv");
                File.WriteAllText(path,body,new UTF8Encoding(true));_signature=body;
                Plugin.Log?.LogInfo("Aircraft roster exported: "+rows.Count+" loaded definitions to "+path);
            }
            catch(Exception ex){Plugin.Log?.LogWarning("Aircraft roster export postponed: "+ex.Message);}
        }
        private static string Csv(string s)=>"\""+(s??"").Replace("\"","\"\"")+"\"";
    }
}
