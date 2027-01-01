using System;
using System.Collections.Generic;
using Overwatch.Game;
using UnityEngine;

// Simulate Unity's legacy digital key codes without loading the game.
namespace UnityEngine
{
    public enum KeyCode
    {
        None = 0, Return = 13, Escape = 27, K = 107,
        RightShift = 303, LeftShift, RightControl, LeftControl, RightAlt, LeftAlt,
        Mouse0 = 323, Mouse3 = 326, JoystickButton0 = 330, JoystickButton3 = 333,
        JoystickButton19 = 349, Joystick1Button0 = 350, Joystick1Button3 = 353,
        Joystick2Button3 = 373, Joystick8Button19 = 509
    }
}

namespace Overwatch.Tests
{
    public sealed class RadioBindingTests
    {
        const KeyCode Axis = KeyCode.Joystick1Button0, Stick = KeyCode.Joystick2Button3;
        const KeyCode Alias = KeyCode.JoystickButton3, Other = KeyCode.Joystick1Button3;
        RadioBindingCapture capture;
        HashSet<KeyCode> held;
        int count;

        void Begin(int slot = 0, params KeyCode[] initial)
        {
            held = new HashSet<KeyCode>(initial);
            capture = new RadioBindingCapture(slot, 0, held.Contains);
        }
        void Frame(float time, params KeyCode[] keys)
        {
            var previous = held;
            held = new HashSet<KeyCode>(keys);
            capture.Poll(time, true, held.Contains, k => held.Contains(k) && !previous.Contains(k));
        }
        void Press(float time, params KeyCode[] keys) { Frame(time,keys); Frame(time+.10f); }
        void Check(bool ok,string name)
        {
            if (!ok) throw new Exception(name);
            Console.WriteLine("PASS "+name);
            count++;
        }
        void Expect(KeyCode key,string name) { Check(capture.Result==key,name); }
        public static void Run() { new RadioBindingTests().Test(); }
        void Test()
        {
            Begin(0,Axis,KeyCode.Mouse0);
            Frame(.1f,Axis);Frame(.4f,Axis);
            Frame(.5f,Axis,Stick,Alias);Frame(.6f,Axis);
            Expect(KeyCode.None,"held detent and menu click ignored, single press provisional");
            Frame(.9f,Axis,Stick,Alias);Frame(1,Axis);
            Expect(Stick,"slot-specific key wins over all-device alias while throttle held");
            Begin();Press(.05f,Axis);Press(.4f,Axis);
            Expect(KeyCode.None,"startup transient does not count");
            Begin();Frame(.4f,Axis);Frame(.42f);Frame(.8f,Axis);Frame(.82f);
            Expect(KeyCode.None,"short throttle pulses ignored");
            Begin();Press(.4f,Axis);Press(.55f,Axis);
            Expect(KeyCode.None,"switch bounce cannot confirm");
            Begin();Press(.4f,Axis);Press(.8f,Stick);Press(1.2f,Stick);
            Expect(Stick,"different real button replaces stray candidate");
            Begin();Press(.4f,Other,Stick,Alias);Press(.8f,Stick);
            Expect(KeyCode.None,"two distinct controllers at once are ambiguous");
            Begin(2);Press(.4f,Other,Alias);Press(.8f,Other,Alias);Press(1.2f,KeyCode.K);
            Expect(KeyCode.None,"explicit device rejects other slots, generic alias and keyboard");
            Press(1.6f,Stick,Alias);Press(2,Stick,Alias);
            Expect(Stick,"explicit device accepts only selected slot");
            Begin(-1);Press(.4f,Stick);Press(.8f,Stick);Expect(KeyCode.None,"keyboard-only mode filters sticks");
            Press(1.2f,KeyCode.Mouse3);Expect(KeyCode.Mouse3,"mouse side button");
            Begin();Press(.5f,Alias);Press(1,Alias);Expect(Alias,"generic-only driver fallback");
            Begin();Press(.5f,KeyCode.Joystick8Button19,KeyCode.JoystickButton19);
            Press(.9f,KeyCode.Joystick8Button19,KeyCode.JoystickButton19);
            Expect(KeyCode.Joystick8Button19,"last Unity joystick slot and button");
            Begin();Frame(.4f,KeyCode.LeftControl);Frame(.5f,KeyCode.LeftControl,KeyCode.K);
            Expect(KeyCode.None,"release required");
            Frame(.6f);Expect(KeyCode.K,"keyboard capture");
            Check(capture.Chord.Length==1&&capture.Chord[0]==KeyCode.LeftControl,"modifier retained at press");
            Begin(2);Press(.4f,Stick);Frame(.8f,KeyCode.Escape);
            Check(capture.Cancelled&&capture.Result==KeyCode.None,"escape cancels in device mode");
            Begin();Frame(.4f,Stick);capture.Poll(.5f,false,held.Contains,k=>false);
            Check(capture.Cancelled&&capture.Result==KeyCode.None,"focus loss cancels");
            Begin();Frame(21,Stick);Check(capture.Cancelled,"timeout cancels");
            Begin();Frame(.4f,Axis);Frame(.7f,Axis,Stick);Frame(.8f,Axis);
            Press(1.2f,Stick);Press(1.6f,Stick);
            Expect(Stick,"overlapping latched switch does not trap capture");
            Begin(0,KeyCode.LeftControl);
            Frame(.5f,KeyCode.LeftControl,KeyCode.K);Frame(.6f,KeyCode.LeftControl);
            Check(capture.Result==KeyCode.K&&capture.Chord.Length==0,"pre-held switch not captured as a modifier");
            Begin();Press(.5f,Stick,KeyCode.LeftShift);Press(.9f,Stick);
            Expect(KeyCode.None,"changing joystick chord needs confirmation");
            Press(1.4f,Stick);Expect(Stick,"matching replacement chord confirmed");
            Check(RadioBindingCapture.SameControl(Alias,Stick)&&RadioBindingCapture.SameControl(Other,Alias),"generic aliases collide with matching slots");
            Check(!RadioBindingCapture.SameControl(Other,Stick)&&!RadioBindingCapture.SameControl(Axis,Alias),"different slots or numbers independent");
            Begin();Frame(.4f,Stick);Frame(.42f,Stick,Alias);Frame(.56f);
            Frame(.9f,Alias);Frame(.92f,Stick,Alias);Frame(1.05f);
            Expect(Stick,"staggered global and device events confirm the physical button");
            Begin();Frame(.4f,Stick);Frame(.42f,Stick,Other,Alias);Frame(.56f);
            Press(.9f,Stick,Alias);Expect(KeyCode.None,"two physical slots still require a retry");
            Press(1.3f,Stick,Alias);Expect(Stick,"clean retry after ambiguous aliases");
            Console.WriteLine(count+" binding checks passed");
        }
    }
}
