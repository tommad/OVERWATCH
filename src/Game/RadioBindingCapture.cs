using System;
using System.Collections.Generic;
using UnityEngine;

namespace Overwatch.Game
{
    // A detent, a virtual controller or a noisy switch can send a perfectly
    // valid series of button events. Only the player can identify the one wanted.
    internal sealed class RadioBindingCapture
    {
        internal const int Auto = 0, KeyboardMouse = -1;
        static readonly KeyCode[] Keys = (KeyCode[])Enum.GetValues(typeof(KeyCode));
        static readonly KeyCode[] Modifiers = {
            KeyCode.LeftControl, KeyCode.RightControl, KeyCode.LeftShift,
            KeyCode.RightShift, KeyCode.LeftAlt, KeyCode.RightAlt
        };
        internal sealed class Choice
        {
            internal readonly KeyCode Key;
            internal readonly KeyCode[] Modifiers;
            internal int Count;
            internal float HeldSince = float.PositiveInfinity;
            internal Choice(KeyCode key, KeyCode[] modifiers)
            {
                Key = key;
                Modifiers = modifiers;
            }
            internal bool Holding(float now) => now - HeldSince >= .25f;
        }

        readonly int device;
        readonly bool allowModifiers;
        readonly float deadline, readyAt;
        readonly HashSet<KeyCode> blocked = new HashSet<KeyCode>();
        readonly List<Choice> choices = new List<Choice>();
        readonly List<KeyCode> edges = new List<KeyCode>();
        readonly float[] lastPhysical = new float[20];
        readonly float[] genericDue = new float[20];
        readonly KeyCode[][] genericChord = new KeyCode[20][];
        KeyCode pending;
        internal IReadOnlyList<Choice> Choices => choices;
        internal bool Picking => device != KeyboardMouse;
        internal KeyCode Result { get; private set; }
        internal KeyCode[] Chord { get; private set; } = Array.Empty<KeyCode>();
        internal string Prompt { get; private set; } = "Get ready…";
        internal bool Cancelled { get; private set; }

        internal RadioBindingCapture(int selected, float now, Func<KeyCode,bool> held, bool shortcuts)
        {
            device = selected;
            allowModifiers = shortcuts;
            readyAt = now + (Picking ? .15f : .30f);
            deadline = now + (Picking ? 90 : 20);
            for (int i=0; i<20; i++) lastPhysical[i] = float.NegativeInfinity;
            foreach (var key in Keys)
                if (key != KeyCode.None && held(key)) blocked.Add(key);
        }

        // Unity reserves 20 consecutive button codes for each of 8 slots.
        internal static int Slot(KeyCode key)
        {
            int index = (int)key - (int)KeyCode.JoystickButton0;
            return index < 0 || (int)key > (int)KeyCode.Joystick8Button19 ? KeyboardMouse : index / 20;
        }
        internal static int Number(KeyCode key) => ((int)key - (int)KeyCode.JoystickButton0) % 20;

        internal static bool SameControl(KeyCode a, KeyCode b)
        {
            if (a == KeyCode.None || b == KeyCode.None) return false;
            if (a == b) return true;
            int x = Slot(a), y = Slot(b);
            return x >= 0 && y >= 0 && (x == Auto || y == Auto) && Number(a) == Number(b);
        }

        KeyCode[] ModifiersAtPress(Func<KeyCode,bool> held)
        {
            if (!allowModifiers) return Array.Empty<KeyCode>();
            var chord = new List<KeyCode>();
            foreach (var mod in Modifiers)
                if (!blocked.Contains(mod) && held(mod)) chord.Add(mod);
            return chord.ToArray();
        }

        // Append only. A noisy button must never move another row under the pointer.
        void Observe(KeyCode key, KeyCode[] chord, float now, bool held)
        {
            Choice choice = null;
            foreach (var item in choices)
                if (item.Key == key && System.Linq.Enumerable.SequenceEqual(item.Modifiers, chord))
                { choice = item; break; }
            if (choice == null)
            {
                choice = new Choice(key, chord);
                choices.Add(choice);
            }
            choice.Count++;
            choice.HeldSince = held ? now : float.PositiveInfinity;
        }

        // Selection accepts only a visible observation from this session. Poll
        // cannot complete a joystick binding, even if the same key pulses forever.
        internal bool Choose(Choice choice, float now, bool focused)
        {
            if (!Picking || Cancelled || Result != KeyCode.None || !focused || now >= deadline ||
                choice == null || !choices.Contains(choice)) return false;
            Result = choice.Key;
            Chord = choice.Modifiers;
            return true;
        }

        internal void Poll(float now, bool focused, Func<KeyCode,bool> held, Func<KeyCode,bool> down)
        {
            if (Cancelled || Result != KeyCode.None) return;
            if (!focused || now >= deadline || down(KeyCode.Escape)) { Cancelled = true; return; }

            foreach (var mod in Modifiers) if (!held(mod)) blocked.Remove(mod);
            edges.Clear();
            foreach (var key in Keys)
            {
                int slot = Slot(key);
                if (Picking ? slot < 0 || device > 0 && slot != device :
                    slot >= 0 || key == KeyCode.None || key == KeyCode.Escape || Array.IndexOf(Modifiers,key) >= 0)
                    continue;
                if (blocked.Contains(key))
                {
                    if (!held(key)) blocked.Remove(key);
                    continue;
                }
                if (!down(key)) continue;
                if (now < readyAt) { blocked.Add(key); continue; }
                if (!edges.Contains(key)) edges.Add(key);
            }
            if (now < readyAt) return;
            if (!Picking)
            {
                if (edges.Count > 1 || (pending != KeyCode.None && edges.Count > 0 && edges[0] != pending))
                {
                    pending = KeyCode.None;
                    Prompt = "Try one key";
                    return;
                }
                if (pending == KeyCode.None)
                {
                    if (edges.Count == 0) { Prompt = "Press a key or mouse button"; return; }
                    pending = edges[0];
                    Chord = ModifiersAtPress(held);
                    Prompt = "Release control";
                }
                if (!held(pending)) Result = pending;
                return;
            }

            foreach (var choice in choices)
                if (!held(choice.Key)) choice.HeldSince = float.PositiveInfinity;
            // A generic event may arrive a frame before or after the physical one.
            // Prefer named slots, without treating two real devices as one switch.
            foreach (var key in edges)
            {
                if (Slot(key) == Auto) continue;
                int number = Number(key);
                lastPhysical[number] = now;
                genericChord[number] = null;
                Observe(key, ModifiersAtPress(held), now, held(key));
            }
            if (device != Auto) return;
            foreach (var key in edges)
            {
                if (Slot(key) != Auto) continue;
                int number = Number(key);
                if (now - lastPhysical[number] < .08f || genericChord[number] != null) continue;
                genericDue[number] = now + .08f;
                genericChord[number] = ModifiersAtPress(held);
            }
            for (int i=0; i<20; i++)
            {
                if (genericChord[i] == null || now < genericDue[i]) continue;
                var key = (KeyCode)((int)KeyCode.JoystickButton0 + i);
                Observe(key, genericChord[i], now, held(key));
                genericChord[i] = null;
            }
        }
    }
}
