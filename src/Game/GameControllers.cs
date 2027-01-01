using System;
using System.Collections.Generic;
using Rewired;

namespace Overwatch.Game
{
    // Read the controller instances Nuclear Option already owns. This adapter
    // never edits a ControllerMap, binds an aircraft action or opens a HID device.
    internal sealed class GameControllers
    {
        sealed class Pad
        {
            internal readonly Joystick Stick;
            internal readonly string Name;
            internal readonly int Count;
            internal readonly bool[] Blocked, Held, Down;
            internal bool First = true;
            internal Pad(Joystick stick)
            {
                Stick = stick;
                Name = stick.name ?? "";
                Count = stick.buttonCount;
                Blocked = new bool[Count];
                Held = new bool[Count];
                Down = new bool[Count];
            }
            internal bool Match(DirectBinding value) => value.IsGame && Name == value.GameName &&
                Count == value.GameCount && value.Code >= 0 && value.Code < Count;
            internal void Read(int n)
            {
                bool held = Stick.GetButton(n);
                bool down = Stick.GetButtonDown(n);
                // Require neutral after assignment, mission return, or reconnect.
                if (First) Blocked[n] = held;
                bool muted = First || Blocked[n];
                if (!held) Blocked[n] = false;
                Down[n] = !muted && !Held[n] && (held || down);
                Held[n] = !muted && held;
            }
        }

        readonly List<Pad> pads = new List<Pad>();
        internal readonly List<DirectPicker.Row> Rows = new List<DirectPicker.Row>();
        internal string Status { get; private set; } = "Waiting for Nuclear Option controllers";
        internal string Inventory { get; private set; } = "";
        string source;
        bool ambiguous;

        // Some menus open before the local player has a controller assignment.
        // Probe the optional global list only in that case, never to drive PTT.
        static IList<Joystick> MenuControllers()
        {
            var helper = ReInput.controllers;
            return helper?.GetType().GetProperty("Joysticks")?.GetValue(helper,null) as IList<Joystick>;
        }
        internal void Clear()
        {
            pads.Clear();
            source = null;
            ambiguous = false;
            Inventory = "";
            foreach (var row in Rows) row.Since = float.PositiveInfinity;
        }
        void Wait(string message)
        {
            if (source != null) Clear();
            Status = message;
        }
        bool Same(IList<Joystick> list, string origin)
        {
            if (source != origin) return false;
            int index=0;
            for (int i = 0; i < list.Count; i++)
            {
                var stick=list[i];
                if (stick==null || stick.buttonCount<=0 || string.IsNullOrWhiteSpace(stick.name)) continue;
                if (index>=pads.Count || !ReferenceEquals(pads[index].Stick,stick) ||
                    stick.buttonCount!=pads[index].Count || stick.name!=pads[index].Name) return false;
                index++;
            }
            return index==pads.Count;
        }
        void Attach(IList<Joystick> list,string origin)
        {
            Clear();
            source = origin;
            var inventory = new List<string>();
            for (int i = 0; i < list.Count; i++)
            {
                var stick = list[i];
                if (stick == null || string.IsNullOrWhiteSpace(stick.name) || stick.buttonCount <= 0) continue;
                var pad = new Pad(stick);
                pads.Add(pad);
                inventory.Add(pad.Name + " (" + pad.Count + " buttons)");
            }
            Inventory = string.Join("   /   ",inventory);
            for (int i=0; i<pads.Count; i++)
                for (int j=0; j<i; j++)
                    if (pads[i].Name==pads[j].Name && pads[i].Count==pads[j].Count) ambiguous=true;
            Status = pads.Count==0 ? "Rewired reports no digital joystick buttons" :
                ambiguous ? "Identical devices detected. Use DirectInput to distinguish them." :
                "Rewired   ·   " + origin + "   ·   " + pads.Count + (pads.Count == 1 ? " controller" : " controllers");
        }
        Pad Find(DirectBinding binding)
        {
            Pad result = null;
            for (int i=0; i<pads.Count; i++)
                if (pads[i].Match(binding))
                {
                    if (result!=null) return null; // never guess between identical devices
                    result=pads[i];
                }
            return result;
        }
        internal bool Signal(DirectBinding binding,bool edge)
        {
            var pad = Find(binding);
            return pad!=null && (edge ? pad.Down[binding.Code] : pad.Held[binding.Code]);
        }
        internal DirectBinding Pick(DirectPicker.Row row) =>
            row!=null && Rows.Contains(row) && Find(row.Binding)!=null ? row.Binding : null;

        // In the picker, collect every digital button the game exposes. In a
        // mission read only the handful of buttons actually bound to the radio.
        internal void Sample(float now, ExtendedBindings flight = null)
        {
            try
            {
                if (!ReInput.isReady) { Wait("Rewired is starting. Try again after loading a flight."); return; }
                var list = GameManager.playerInput?.controllers?.Joysticks;
                string origin = "Player";
                if ((list==null || list.Count==0) && flight==null)
                {
                    list=MenuControllers();
                    origin="Menu preview";
                }
                if (list==null || list.Count==0)
                {
                    Wait("No assigned controllers. Open this screen again in a solo flight.");
                    return;
                }
                if (!Same(list,origin)) Attach(list,origin);
                if (flight!=null)
                {
                    foreach (var key in flight.Active)
                        if (key.IsGame) Find(key)?.Read(key.Code);
                }
                else
                {
                    foreach(var pad in pads)
                    {
                        for (int i=0;i<pad.Count;i++)
                        {
                            pad.Read(i);
                            if (!pad.Down[i]) continue;
                            DirectPicker.Row row=null;
                            foreach(var candidate in Rows)
                                if (pad.Match(candidate.Binding) && candidate.Binding.Code==i) {row=candidate;break;}
                            if (row==null)
                            {
                                row=new DirectPicker.Row{Binding=new DirectBinding(pad.Name,pad.Count,i),DeviceName=pad.Name};
                                Rows.Add(row);
                            }
                            row.Count++;
                            row.Since=now;
                        }
                    }
                    foreach(var row in Rows)
                        if(!Signal(row.Binding,false)) row.Since=float.PositiveInfinity;
                }
                foreach(var pad in pads) pad.First=false;
            }
            catch (Exception error)
            {
                Clear();
                Status="Rewired unavailable ("+error.GetType().Name+"). Try Standard.";
            }
        }
    }
}
