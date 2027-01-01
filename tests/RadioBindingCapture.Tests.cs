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
        Mouse0 = 323, Mouse3 = 326, JoystickButton0 = 330, JoystickButton2 = 332, JoystickButton3 = 333,
        JoystickButton19 = 349, Joystick1Button0 = 350, Joystick1Button2 = 352, Joystick1Button3 = 353,
        Joystick2Button3 = 373, Joystick8Button19 = 509
    }
}

namespace Overwatch.Tests
{
    public sealed class RadioBindingTests
    {
        const KeyCode Noise = KeyCode.Joystick1Button2, Stick = KeyCode.Joystick2Button3;
        const KeyCode Alias = KeyCode.JoystickButton3, Other = KeyCode.Joystick1Button3;
        RadioBindingCapture capture;
        HashSet<KeyCode> held;
        int count;

        void Begin(int slot = 0, params KeyCode[] initial)
        {
            held = new HashSet<KeyCode>(initial);
            capture = new RadioBindingCapture(slot, 0, held.Contains, true);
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
            // From the video, relative to the click at ~16.65 seconds. A
            // duplicate signal won RC1 capture without intentional confirmation.
            Begin();
            Frame(.32f, Noise); Frame(.43f); Frame(.73f, Noise); Frame(.80f);
            Expect(KeyCode.None,"RC1 video timing cannot select a binding");
            Check(capture.Choices.Count==1 && capture.Choices[0].Count==2,"two pulses share one row");
            var unwanted = capture.Choices[0];
            Frame(.91f,Noise,Other); Frame(.93f,Noise); Frame(.96f);
            Check(capture.Choices.Count==2,"simultaneous button on same device survives a 20 ms tap");
            var wanted = capture.Choices[1];
            for (int i=0; i<150; i++) Press(1+i*.18f,Noise);
            Check(capture.Result==KeyCode.None && capture.Choices[1]==wanted &&
                  capture.Choices[0]==unwanted && unwanted.Count==153,"button chatter cannot reorder, select or evict rows");
            Check(capture.Choose(wanted,29,true),"manual selection can pick a released key");
            Expect(Other,"chosen key wins over last noisy button");
            Check(!capture.Choose(unwanted,30,true),"selection cannot be replaced by another event");

            Begin(0,Noise,KeyCode.Mouse0);
            Frame(.4f, Noise, Stick, Alias); Frame(.8f,Noise,Stick,Alias);
            Check(capture.Choices.Count==1 && capture.Choices[0].Key==Stick,"held detent, menu click and generic alias ignored");
            Check(capture.Choices[0].Holding(.8f),"long press identified independently");
            Frame(.9f,Noise); Check(!capture.Choices[0].Holding(1),"held marker clears on release");
            Frame(1); Press(1.1f,Noise);
            Check(capture.Choices.Count==2 && capture.Choose(capture.Choices[1],2,true),"button 2 remains usable when intentional");
            Expect(Noise,"button 2 never blacklisted globally");

            Begin(); Press(.05f,Noise); Frame(.4f);
            Check(capture.Choices.Count==0,"startup transient ignored");
            Begin(); Press(.4f,Other,Stick,Alias); Frame(.65f);
            Check(capture.Choices.Count==2 && capture.Result==KeyCode.None,"two slots can report same number together");
            Check(capture.Choose(capture.Choices[1],1,true) && capture.Result==Stick,"select second controller");
            Begin(2); Press(.4f,Other,Alias); Press(.8f,Noise,KeyCode.K); Frame(1.1f);
            Check(capture.Choices.Count==0,"explicit device rejects other slots, generic alias and keyboard");
            Press(1.6f,Stick,Alias); Press(2,Stick,Alias);
            Check(capture.Choices.Count==1 && capture.Choices[0].Count==2 && capture.Result==KeyCode.None,"specific device still requires player selection");

            Begin(-1); Press(.4f,Stick); Press(.8f,Stick);
            Expect(KeyCode.None,"keyboard-only mode filters sticks");
            Press(1.2f,KeyCode.Mouse3); Expect(KeyCode.Mouse3,"mouse side button");
            Begin(-1); Press(.4f,KeyCode.Mouse0); Expect(KeyCode.Mouse0,"keyboard mode can still bind left mouse");
            Begin(); Press(.4f,KeyCode.Mouse0); Press(.7f,KeyCode.K);
            Check(capture.Result==KeyCode.None && capture.Choices.Count==0,"clicking a picker row or typing cannot create a choice");
            Begin(); Press(.5f,Alias); Frame(.8f);
            Check(capture.Choices.Count==1 && capture.Choose(capture.Choices[0],1,true) && capture.Result==Alias,"generic-only driver fallback");
            Begin(); Press(.5f,KeyCode.Joystick8Button19,KeyCode.JoystickButton19); Frame(.8f);
            Check(capture.Choices.Count==1 && capture.Choices[0].Key==KeyCode.Joystick8Button19 &&
                  RadioBindingCapture.Number(capture.Choices[0].Key)==19,"last legacy joystick slot and button");
            Begin(-1); Frame(.4f,KeyCode.LeftControl); Frame(.5f,KeyCode.LeftControl,KeyCode.K);
            Expect(KeyCode.None,"keyboard release required");
            Frame(.6f); Expect(KeyCode.K,"keyboard capture");
            Check(capture.Chord.Length==1&&capture.Chord[0]==KeyCode.LeftControl,"modifier retained at press");
            Begin(2); Press(.4f,Stick); Frame(.8f,KeyCode.Escape);
            Check(capture.Cancelled && !capture.Choose(capture.Choices[0],1,true),"escape cancels pending choice");
            Begin(2); Press(.4f,Stick);
            Check(!capture.Choose(capture.Choices[0],.6f,false),"unfocused click cannot bind");
            capture.Poll(.7f,false,held.Contains,k=>false);
            Check(capture.Cancelled && !capture.Choose(capture.Choices[0],1,true),"focus loss cancels");
            Begin(); Press(.5f,Stick);
            Check(!capture.Choose(capture.Choices[0],91,true),"deadline also checked on click");
            Frame(91); Check(capture.Cancelled,"picker timeout");
            Begin(-1); Frame(21); Check(capture.Cancelled,"keyboard timeout");
            Begin(); Press(.5f,Other);
            Check(!capture.Choose(wanted,1,true) && !capture.Choose(null,1,true),"reject stale or empty rows");
            Begin(0,KeyCode.LeftControl);
            Frame(.4f,KeyCode.LeftControl,Stick); Frame(.6f,KeyCode.LeftControl);
            Check(capture.Choices[0].Modifiers.Length==0,"pre-held modifier ignored");
            Begin(); Press(.4f,Stick,KeyCode.LeftShift); Press(.9f,Stick);
            Check(capture.Choices.Count==2 && capture.Choices[1].Modifiers.Length==0,"shortcut and plain button remain separate");
            Check(capture.Choose(capture.Choices[0],1.2f,true)&&capture.Chord[0]==KeyCode.LeftShift,"selected shortcut keeps original modifier");
            Begin(); capture = new RadioBindingCapture(0,0,held.Contains,false);
            Press(.4f,Stick,KeyCode.LeftShift); Press(.9f,Stick);
            Check(capture.Choices.Count==1 && capture.Choices[0].Modifiers.Length==0,"PTT has no modifiers");
            Check(RadioBindingCapture.SameControl(Alias,Stick)&&RadioBindingCapture.SameControl(Other,Alias),"generic aliases collide with matching slots");
            Check(!RadioBindingCapture.SameControl(Other,Stick)&&!RadioBindingCapture.SameControl(Noise,Alias),"different slots or numbers independent");
            Begin(); Frame(.4f,Stick);Frame(.42f,Stick,Alias);Frame(.56f);
            Frame(.9f,Alias);Frame(.92f,Stick,Alias);Frame(1.05f);
            Check(capture.Choices.Count==1 && capture.Choices[0].Count==2 && capture.Choices[0].Key==Stick,"staggered generic and specific aliases coalesce");
            Begin(); Frame(.4f,Noise);Frame(.43f,Noise,Other);Frame(.6f,Noise);
            Frame(.7f,Noise,Other);Frame(.9f,Noise);
            Check(capture.Choices.Count==2 && capture.Choices[1].Count==2,"latched input cannot starve another control");
            Begin(); Frame(.4f,Noise,Other,Stick,KeyCode.Joystick1Button0,KeyCode.Joystick8Button19);
            Frame(.5f); Frame(.6f,Noise,Other,Stick,KeyCode.Joystick1Button0,KeyCode.Joystick8Button19,KeyCode.LeftShift);
            Check(capture.Choices.Count==10 && capture.Choose(capture.Choices[9],.7f,true)
                && capture.Result==KeyCode.Joystick8Button19,"selection beyond first page");
            Console.WriteLine(count+" binding checks passed");
        }
    }
}
