using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using BepInEx.Configuration;
using Overwatch.Comms;
using Overwatch.Game;
using UnityEngine;

namespace UnityEngine {
    public enum KeyCode {
        None, Backspace, F10, Mouse3, Mouse4, LeftArrow, RightArrow, UpArrow, DownArrow,
        PageUp, PageDown, Keypad0, Keypad5, Return, LeftControl, RightControl,
        LeftShift, RightShift, LeftAlt, RightAlt, Escape, JoystickButton0=330, Joystick8Button19=509
    }
}
namespace BepInEx { internal static class Paths {internal static string GameRootPath=>".";} }
namespace BepInEx.Configuration {
    internal struct KeyboardShortcut {
        internal KeyCode MainKey;
        internal KeyCode[] Modifiers;
        internal KeyboardShortcut(KeyCode key,params KeyCode[] mods){MainKey=key;Modifiers=mods;}
    }
    internal class AcceptableValueRange<T> {
        internal T MinValue,MaxValue;
        internal AcceptableValueRange(T min,T max){MinValue=min;MaxValue=max;}
    }
    internal class ConfigDescription {
        internal object AcceptableValues;
        internal object[] Tags;
        internal ConfigDescription(string help,object acceptable=null,params object[] tags){AcceptableValues=acceptable;Tags=tags;}
    }
    internal class ConfigEntryBase {
        internal ConfigDescription Description;
        internal object BoxedValue,DefaultValue;
    }
    internal class ConfigEntry<T>:ConfigEntryBase {
        internal event EventHandler SettingChanged;
        internal T Value {get=>(T)BoxedValue; set{BoxedValue=value;SettingChanged?.Invoke(this,EventArgs.Empty);}}
    }
    internal class ConfigFile {
        internal readonly Dictionary<string,ConfigEntryBase> All=new Dictionary<string,ConfigEntryBase>();
        internal ConfigEntry<T> Bind<T>(string s,string k,T value,string help)=>Bind(s,k,value,new ConfigDescription(help));
        internal ConfigEntry<T> Bind<T>(string s,string k,T value,ConfigDescription description){
            var entry=new ConfigEntry<T>{Description=description,DefaultValue=value,BoxedValue=value};
            if(k=="PlayerCallsign")entry.BoxedValue="Fargo 1-1";
            if(k=="AwacsCallsign")entry.BoxedValue="Unexpected";
            All.Add(s+"/"+k,entry);return entry;
        }
        internal void Save(){}
    }
}
namespace Overwatch {
    internal enum RadioCueStyle {Mbitr,Prc,TowerBeep}
    internal static class RadioReceiveMix {internal static float MonitoredGain;}
}
namespace Overwatch.Support {
    public static class SupportTests {
        static void Check(bool ok,string test){
            if(!ok)throw new Exception(test);
            Console.WriteLine("PASS "+test);
        }
        static void Wait(SupportClient client){
            var until=DateTime.UtcNow.AddSeconds(4);
            while((client.Sending||client.Checking)&&DateTime.UtcNow<until){client.Tick();Thread.Sleep(1);}
            if(client.Sending||client.Checking)throw new Exception("worker stalled");
        }
        public static void Run(string root,string sample,string shippedSupportDirectory){
            var file=new ConfigFile();
            var config=new Config(file);
            Check(!file.All.ContainsKey("General/PlayerCallsign")&&config.EffectivePlayerCallsign=="Falcon 1-1","legacy custom pilot ignored");
            config.AwacsCallsign.Value="Fargo";
            Check(config.AwacsCallsign.Value=="Overwatch","fixed controller restored");
            var notice=file.All.First().Value.Description.Tags.OfType<ConfigurationManagerAttributes>().Single();
            Check(notice.ReadOnly==true&&notice.Browsable==true&&notice.Order==int.MaxValue,"read-only F1 warning and native controls");
            for(int i=1;i<=64;i++)
                if(!PlayerRadioIdentity.Assign(i)||config.EffectivePlayerCallsign!="Falcon 1-"+i)throw new Exception("host slot "+i);
            Check(!PlayerRadioIdentity.Assign(65)&&config.EffectivePlayerCallsign=="Falcon 1-64","host slots 1 to 64 and invalid slot rejection");
            PlayerRadioIdentity.Reset();Check(config.EffectivePlayerCallsign=="Falcon 1-1","reset local callsign after multiplayer");
            var model=new RadioSettingsModel(config);
            var advanced=model.Items.Where(x=>x.Group.StartsWith("Advanced/")).ToList();
            Check(advanced.Count==78&&model.Items.Count==model.Items.Select(x=>x.Entry).Distinct().Count(),"78 advanced controls without duplicate bindings");
            foreach(var item in advanced){
                if(item.Draft is float f&&(f<item.Min||f>item.Max))throw new Exception(item.Label+" range");
                if(item.Draft is string)throw new Exception("free-form advanced setting");
            }
            var splash=advanced.Single(x=>x.Entry==config.SplashCalls);
            splash.Draft=true;model.Discard();
            Check(!config.SplashCalls.Value&&!(bool)splash.Draft,"cancel leaves settings unchanged");
            config.LandingCalls.Value=false;
            splash.Draft=true;
            Check(model.Apply(out _)&&config.SplashCalls.Value&&!config.LandingCalls.Value,"apply preserves unrelated F1 changes");
            model.ResetSection("Combat");
            Check(config.SplashCalls.Value&&model.Apply(out _)&&!config.SplashCalls.Value&&!config.LandingCalls.Value,"reset staged for one section only");
            var gain=advanced.Single(x=>x.Entry==config.RadioDistortion);
            gain.Draft=float.NaN;Check(!model.Apply(out _),"invalid slider rejected");
            string url=SupportHttp.Releases+"/tag/";
            Check(SupportHttp.ReleaseVersion(url+"overwatch-v1.12.1")>new Version("1.12.0")&&
                SupportHttp.ReleaseVersion("/tommad/OVERWATCH/releases/tag/v1.9")<new Version("1.12.0"),"numeric release ordering");
            Check(SupportHttp.ReleaseVersion(url+"v1.13.0-rc.1")==null&&SupportHttp.ReleaseVersion(url+"bad")==null&&
                SupportHttp.ReleaseVersion("https://other.example/tommad/OVERWATCH/releases/tag/v9.0")==null,"ignore prerelease, foreign redirect and invalid tags");
            Check(SupportHttp.LoadRelay(root)==null,"copy-only support when no endpoint ships");
            var shipped=SupportHttp.LoadRelay(shippedSupportDirectory);
            Check(shipped!=null&&shipped.Host.EndsWith(".workers.dev",StringComparison.Ordinal),"packaged public report destination");
            var endpoint=SupportHttp.Relay("https://reports.example/v1/reports");
            Check(endpoint!=null&&SupportHttp.Relay("https://discord.com/api/webhooks/123/fixture")==null&&
                SupportHttp.Relay("http://reports.example/v1/reports")==null&&SupportHttp.Relay("https://reports.example/v1/reports?secret=1")==null,"only public HTTPS report route accepted");
            var path=Path.Combine(root,"fixture.log");
            string prefix="[Info   :Overwatch | Dynamic Radio Network] ";
            File.WriteAllLines(path,new[]{new string('x',280000),"[Info :OtherMod] unrelated-data",prefix+"Speech recognition: READY",
                prefix+@"C:\Users\private\config",prefix+"Speech diagnostic: private speech",prefix+"[Awacs] dialogue",
                prefix+"https://example.test/secret",prefix+"api_key=hidden",prefix+"192.0.2.4",prefix+"test@example.org",
                prefix+"Clearance recording unavailable", "  at Overwatch.Comms.Example()"});
            var report=BugReport.Prepare("No response\npassword=private","1.12.0","0.35",path," @Rescue.1_2 ");
            Check(report.Text.Contains("\nDiscord username (provided by player)\nrescue.1_2\n\n")&&!report.Text.Contains("@Rescue"),"optional Discord contact is normalized and previewed as plain text");
            Check(!BugReport.Prepare("No reply","1.12.0","0.35",path,"  ").Text.Contains("Discord username"),"blank contact is omitted");
            Check(BugReport.Prepare("No reply","1.12.0","0.35",path+".missing","reply_here").Text.Contains("reply_here"),"optional contact works without a log");
            Check(BugReport.TryDiscord(new string('a',32),out _),"full length Discord username");
            foreach(string invalid in new[]{"x","a..b","a b","@everyone","@here","<@123>","a\nb","somebody@example.org",new string('a',33)})
            {
                try { BugReport.Prepare("No reply","1.12.0","0.35",path,invalid);throw new Exception("invalid Discord contact accepted"); }
                catch (ArgumentException) {}
            }
            Check(true,"invalid contacts rejected before upload");
            Check(report.HasLog&&report.Text.Contains("READY")&&report.Text.Contains("Clearance recording")&&report.Text.Contains("Example()")&&
                !new[]{"password=private","private speech","Users","unrelated-data","dialogue","example.test","hidden","192.0.2.4","test@example.org"}.Any(report.Text.Contains),"bounded report keeps useful evidence and drops sensitive lines");
            File.WriteAllText(path,prefix+"later event");
            Check(!BugReport.Prepare("Radio silent","1.12.0","0.35",path+".missing").HasLog,"missing log is labeled as description only");
            int count=0;string sent=null;
            var client=new SupportClient("1.12.0",endpoint,()=>new Version("1.12.1"),(uri,text)=>{sent=text;count++;return true;});
            client.Check(0);Wait(client);
            Check(count==0&&client.NewVersion!=null&&!client.CanCheck(1),"checking releases never uploads a report");
            client.Send(report,2);client.Send(report,2);Wait(client);
            Check(count==1&&client.Sent&&sent==report.Text&&!sent.Contains("later event")&&!client.CanSend(60),"send only the reviewed snapshot once");
            var offline=new SupportClient("1.12.0",null,()=>throw new IOException(),(uri,text)=>true);
            offline.Check(0);Wait(offline);
            Check(!offline.CanSend(100)&&offline.NewVersion==null&&offline.UpdateStatus.Contains("Could not"),"unconfigured and offline behavior");
            var failed=new SupportClient("1.12.0",endpoint,()=>new Version("1.12.0"),(uri,text)=>false);
            failed.Check(0);failed.Send(report,0);Wait(failed);
            Check(!failed.Sent&&!failed.CanSend(1)&&failed.CanSend(16)&&failed.NewVersion==null,"unconfirmed send requires manual retry and equal version has no alert");
            var rc=new SupportClient("1.12.1",endpoint,()=>new Version("1.12.1"),(uri,text)=>false,true);
            rc.Check(0);Wait(rc);
            Check(rc.NewVersion!=null,"stable release replaces a prerelease with the same numeric version");
            if(!string.IsNullOrEmpty(sample)){
                var actual=BugReport.Prepare("Voice issue","1.12.0","0.35",sample);
                Check(actual.HasLog&&actual.Text.Contains("Speech recognition: READY")&&actual.Text.Contains("Clearance recording unavailable")&&
                    !actual.Text.Contains("NuclearOption-VWS")&&!actual.Text.Contains(@"C:\Users\"),"local sample retains recognition and recording evidence only");
            }
        }
    }
}
