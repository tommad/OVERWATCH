// Offline fixture. No game assemblies or physical controllers required.
using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Overwatch.Game;
using UnityEngine;

namespace UnityEngine
{
    internal static class Application { public static bool isFocused=true; }
    internal static class Time { public static int frameCount; public static float unscaledTime=>frameCount*.1f; }
}
namespace BepInEx
{
    internal class UnityInput
    {
        public static UnityInput Current=new UnityInput();
        internal KeyCode edge,modifier;
        public bool GetKeyDown(KeyCode key)=>key==edge;
        public bool GetKey(KeyCode key)=>key==modifier;
    }
}
namespace Rewired
{
    public class Joystick
    {
        public string name;
        public int buttonCount;
        public bool[] held=new bool[320],down=new bool[320];
        public int reads;
        public bool GetButton(int i){reads++;return held[i];}
        public bool GetButtonDown(int i)=>down[i];
    }
    public class Controls { public IList<Joystick> Joysticks {get;}=new List<Joystick>(); }
    public class Player { public Controls controllers=new Controls(); }
    public static class ReInput { public static bool isReady; public static Controls controllers=new Controls(); }
}
internal static class GameManager { public static Rewired.Player playerInput; }
namespace Overwatch.Game
{
    internal static class RadioSettingsMenu { internal static bool IsOpen; }


    internal static class GameControllerTests
    {
        static void Check(bool ok,string label)
        {
            if(!ok)throw new Exception(label);
            Console.WriteLine("PASS "+label);
        }
        internal static void Run(Config cfg,RadioSettingsModel model,RadioSetting[] bindings)
        {
            var fixture=new Rewired.Joystick{name="Throttle + / test",buttonCount=256};
            var picker=new GameControllers();
            picker.Sample(0);
            Check(picker.Rows.Count==0&&picker.Status.Contains("starting"),"wait for game controller startup");
            Rewired.ReInput.isReady=true;
            Rewired.ReInput.controllers.Joysticks.Add(fixture);
            picker.Sample(.1f);
            Check(picker.Status.Contains("preview")&&picker.Inventory.Contains("256"),"menu preview displays game device count");
            GameManager.playerInput=new Rewired.Player();
            var sticks=GameManager.playerInput.controllers.Joysticks;
            sticks.Add(new Rewired.Joystick{name="axes only",buttonCount=0});
            sticks.Add(fixture);
            fixture.held[3]=true;
            picker.Sample(.2f);
            fixture.held[200]=fixture.held[2]=true;
            picker.Sample(.3f);
            fixture.held[2]=false;
            picker.Sample(.7f);
            Check(picker.Rows.Count==2 && picker.Rows[1].Held(.7f) && !picker.Rows[0].Held(.7f),
                "pre-held, noisy and intended controls stay separate");
            var key=picker.Pick(picker.Rows[1]);
            Check(key.Code==200 && key.GameCount==256 && key.Label=="Button 201" && key.Equals(DirectBinding.Parse(key.Save())),
                "native binding beyond 128 is stored using game button index");
            Check(DirectBinding.Parse("rw1/23/23/VEVTVA==")==null&&DirectBinding.Parse("rw1/23/2/bad!")==null,
                "reject out-of-range or malformed game bindings");
            var before=new object[bindings.Length];
            for(int i=0;i<bindings.Length;i++){
                before[i]=bindings[i].Draft;
                bindings[i].Draft=new DirectBinding(fixture.name,256,150+i);
            }
            Check(model.Apply(out _),"all 13 game bindings can coexist");
            var reload=new RadioSettingsModel(cfg);
            foreach(var action in reload.Items)if(action.Binding)
                Check(action.Draft is DirectBinding button&&button.IsGame,"reopen game input for "+action.Label);
            bindings[1].Draft=bindings[0].Draft;
            Check(!model.Apply(out _),"reject competing game inputs");
            model.Discard();
            cfg.Extended.Get(cfg.QuickRadioOpen,out var menu);
            cfg.Extended.Get(cfg.VoicePushToTalkKey,out var ptt);
            void Step(){Time.frameCount++;DirectRadio.BeforeFlight(cfg,true);}
            bool Open()=>DirectRadio.Down(cfg,cfg.QuickRadioOpen);
            bool Talk()=>DirectRadio.Held(cfg,cfg.VoicePushToTalkKey);
            fixture.held[ptt.Code]=true;
            Step();
            Check(!Talk(),"entry with PTT held stays silent");
            fixture.held[ptt.Code]=false;Step();
            fixture.held[menu.Code]=fixture.held[ptt.Code]=true;
            fixture.reads=0;Step();
            Check(Open()&&Talk()&&fixture.reads==13,"in flight read only the 13 assigned controls");
            Step();Check(!Open()&&Talk(),"menu fires once while PTT stays down");
            Application.isFocused=false;Step();Check(!Talk(),"focus loss cuts PTT");
            Application.isFocused=true;Step();Check(!Talk(),"return requires neutral");
            fixture.held[menu.Code]=fixture.held[ptt.Code]=false;Step();
            fixture.down[menu.Code]=true;Step();
            Check(Open(),"short game GetButtonDown pulse survives");
            fixture.down[menu.Code]=false;fixture.held[ptt.Code]=true;Step();
            Check(Talk(),"PTT resumes after a fresh edge");
            sticks.Clear();Step();Check(!Talk(),"global menu controller cannot transmit without pilot assignment");
            sticks.Add(fixture);Step();Check(!Talk(),"reconnection with PTT held stays silent");
            fixture.held[ptt.Code]=false;Step();
            sticks.Add(new Rewired.Joystick{name=fixture.name,buttonCount=fixture.buttonCount});Step();
            fixture.held[ptt.Code]=true;Step();
            picker.Sample(2f);
            Check(!Talk()&&picker.Pick(picker.Rows[1])==null,"two identical devices fail closed");
            sticks.Clear();sticks.Add(fixture);fixture.held[ptt.Code]=false;Step();
            fixture.held[ptt.Code]=true;Step();Check(Talk(),"device reordering keeps matching controller");
            var delay=model.Items.Find(x=>x.Entry==cfg.RadioRepeatDelayMs);
            Check(delay.Min==0 && delay.Max==500 && (float)delay.Draft==200,"200 ms delay slider with disable and 500 ms limits");
            cfg.Extended.Get(cfg.QuickRadioConfirm,out var confirm);
            cfg.Extended.Get(cfg.QuickRadioDown,out var move);
            bool Confirm()=>DirectRadio.Down(cfg,cfg.QuickRadioConfirm);
            fixture.down[confirm.Code]=true;Step();
            Check(Confirm(),"first confirm responds immediately");
            fixture.held[ptt.Code]=false;
            fixture.down[move.Code]=true;Step();
            Check(!Confirm()&&DirectRadio.Down(cfg,cfg.QuickRadioDown)&&!Talk(),"other command and PTT release work during repeat delay");
            fixture.down[move.Code]=false;
            fixture.held[ptt.Code]=true;Step();
            Check(!Confirm()&&Talk(),"third confirm pulse ignored while PTT resumes");
            for(int i=0;i<8;i++){Step();Check(!Confirm(),"sustained chatter cannot repeatedly confirm");}
            fixture.down[confirm.Code]=false;Step();Step();
            fixture.down[confirm.Code]=true;Step();
            Check(Confirm(),"intentional confirm works after a quiet interval");
            delay.Draft=0f;
            Check(model.Apply(out _),"save disabled delay");
            Step();Check(Confirm(),"zero permits fast consecutive taps");
            fixture.down[confirm.Code]=false;
            delay.Draft=500f;
            Check(model.Apply(out _),"apply maximum delay");
            RadioSettingsMenu.IsOpen=true;Step();Check(!Talk(),"settings cannot key the mic");
            RadioSettingsMenu.IsOpen=false;
            for(int i=0;i<bindings.Length;i++)bindings[i].Draft=before[i];
            Check(model.Apply(out _)&&!cfg.Extended.Any,"restore original bindings after game input");
            DirectRadio.SetPicker(false);
            var input=BepInEx.UnityInput.Current;
            input.edge=cfg.RadioChannelNext.Value.MainKey;
            bool Channel()=>DirectRadio.Down(cfg,cfg.RadioChannelNext);
            Step();Check(!Channel(),"shortcut still requires modifier");
            input.modifier=KeyCode.LeftControl;
            Step();Check(Channel(),"valid shortcut responds immediately");
            Time.frameCount+=4;
            Check(!Channel(),"keyboard and channel actions respect maximum delay");
            Time.frameCount+=6;
            Check(Channel(),"keyboard accepts deliberate second press");
            Time.frameCount=1;
            Check(Channel(),"a clock reset does not freeze the radio");
            input.edge=input.modifier=KeyCode.None;
            delay.Draft=200f;
            Check(model.Apply(out _),"restore repeat delay");
        }
    }
}
