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
            var radioBindings=model.Items.Where(x=>x.Binding).ToArray();
            Check(radioBindings.Length==13,"all thirteen radio bindings accounted for");
            foreach(var binding in radioBindings){
                var selected=(KeyCode)353;
                binding.Draft=binding.Draft is KeyboardShortcut ? (object)new KeyboardShortcut(selected) : selected;
                var before=binding.Entry.BoxedValue;
                var saved=binding.Draft;
                if(!model.Apply(out _)||!Equals(saved,binding.Entry.BoxedValue))throw new Exception("apply "+binding.Label);
                binding.Draft=before;
                if(!model.Apply(out _))throw new Exception("restore "+binding.Label);
            }
            Check(true,"controller choice applies and restores across all thirteen actions");
            radioBindings[0].Draft=new KeyboardShortcut((KeyCode)333);
            radioBindings[1].Draft=new KeyboardShortcut((KeyCode)353);
            Check(!model.Apply(out _),"generic and slot-specific overlap blocked before save");
            model.Discard();
            var device = Guid.NewGuid();
            var other = Guid.NewGuid();
            var high = new DirectBinding(device, 95);
            Check(DirectBinding.Parse(high.Save()).Equals(high) && high.Label=="Button 96", "device and high-numbered button survive serialization");
            Check(DirectBinding.Parse("bad")==null && DirectBinding.Parse(device.ToString("N")+"/160")==null &&
                  DirectBinding.Parse(Guid.Empty.ToString("N")+"/10")==null,"bad overrides ignored");
            foreach(var binding in radioBindings){
                var before=binding.Draft;
                binding.Draft=high;
                if(!model.Apply(out _) || !Equals(binding.Entry.BoxedValue,before))throw new Exception("underlying bind changed "+binding.Label);
                var copied=new RadioSettingsModel(config).Items.Single(x=>x.Entry==binding.Entry);
                if(!high.Equals(copied.Draft)||!config.Extended.Get(binding.Entry,out var saved)||!saved.Equals(high))
                    throw new Exception("Windows bind "+binding.Label);
                binding.Draft=before;
                if(!model.Apply(out _)||config.Extended.Any||!Equals(binding.Draft,before))throw new Exception("restore "+binding.Label);
            }
            Check(true,"all 13 Windows bindings survive settings reopen and can revert to legacy input");
            radioBindings[0].Draft=high;
            radioBindings[1].Draft=new DirectBinding(device,95);
            Check(!model.Apply(out _)&&!config.Extended.Any,"one DirectInput button cannot drive two actions");
            radioBindings[1].Draft=new DirectBinding(other,95);
            Check(model.Apply(out _),"identical button numbers on separate devices work");
            radioBindings[0].Draft=new DirectBinding(other,55);
            model.Discard();
            Check(high.Equals(radioBindings[0].Draft),"discard restores saved controller");
            foreach(var binding in radioBindings)binding.Draft=binding.Entry.BoxedValue;
            Check(model.Apply(out _)&&!config.Extended.Any,"restore keyboard and mouse after direct selection");
            var packet = new byte[DirectState.Bytes];
            for(int i=128;i<packet.Length;i++)packet[i]=255;
            var input = new DirectState(device,"test");
            var second = new DirectState(other,"test");
            var devices = new[]{second,input};
            var picker = new DirectPicker();
            packet[95]=128;
            input.Update(packet,4);picker.Update(devices,0);
            Check(!input.Active(95,false)&&picker.Rows.Count==0,"no hot mic when already held");
            packet[95]=0;input.Update(packet,4);
            packet[95]=128;packet[2]=128;input.Update(packet,4);picker.Update(devices,.1f);
            Check(input.Active(95,true)&&DirectPicker.Read(devices,high,false)&&picker.Rows.Count==2,"high button selectable with simultaneous legacy-range noise");
            var wanted=picker.Rows[1];
            for(int n=0;n<100;n++){
                packet[2]=(byte)((n%2)*128);
                input.Update(packet,4);picker.Update(devices,.11f+n*.01f);
                if(input.Active(95,true)||!input.Active(95,false))throw new Exception("repeated shortcut while PTT held");
            }
            Check(wanted.Count==1&&wanted.Held(1.2f)&&picker.Rows[0].Count==51,"one edge and steady held state during 50 noise pulses");
            packet[95]=0;input.Update(packet,4);picker.Update(devices,1.3f);
            Check(!input.Active(95,false)&&!wanted.Held(1.3f)&&high.Equals(picker.Pick(devices,wanted)),"release ends PTT and preserves mouse choice");
            input.Lost();packet[95]=128;
            Check(!DirectPicker.Read(devices,high,false)&&picker.Pick(devices,wanted)==null,"offline device cannot be used");
            input.Update(packet,4);Check(!input.Active(95,false),"reconnect requires release");
            packet[95]=0;input.Update(packet,4);packet[95]=128;input.Update(packet,4);
            Check(input.Active(95,true),"button can transmit again after neutral");
            for (int n=0;n<128;n++){
                Array.Clear(packet,0,128);input.Update(packet,4);
                packet[n]=128;input.Update(packet,4);
                if(!input.Active(n,true)||!input.Active(n,false))throw new Exception("button index "+n);
            }
            Check(true,"all 128 buttons including the last work independently");
            for(int h=0;h<4;h++)for(int d=0;d<8;d++){
                Buffer.BlockCopy(BitConverter.GetBytes(d*4500),0,packet,128+4*h,4);input.Update(packet,4);
                if(!input.Active(128+h*8+d,true))throw new Exception("hat "+h+" direction "+d);
            }
            Check(true,"four hats with eight distinct directions each");
            input.Update(new byte[144],0); Check(!input.Active(128,false),"missing hat stays neutral");
            input.Update(null,0); Check(!input.Online,"invalid packet releases all inputs");
            GameControllerTests.Run(config,model,radioBindings);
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
