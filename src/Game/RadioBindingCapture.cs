using System;
using System.Collections.Generic;
using UnityEngine;

namespace Overwatch.Game
{
    // Capture digital KeyCodes only. A throttle detent can appear as a button,
    // and Unity can report both an all-device alias and a slot-specific key.
    internal sealed class RadioBindingCapture
    {
        internal const int Auto = 0, KeyboardMouse = -1;
        const float Settle = .30f, MinimumHold = .05f, RepeatGap = .15f;
        static readonly KeyCode[] Keys = (KeyCode[])Enum.GetValues(typeof(KeyCode));
        static readonly KeyCode[] Modifiers = {
            KeyCode.LeftControl, KeyCode.RightControl, KeyCode.LeftShift,
            KeyCode.RightShift, KeyCode.LeftAlt, KeyCode.RightAlt
        };
        readonly int device;
        readonly float deadline;
        readonly HashSet<KeyCode> blocked = new HashSet<KeyCode>();
        readonly List<KeyCode> chord = new List<KeyCode>();
        readonly HashSet<KeyCode> preheldModifiers = new HashSet<KeyCode>();
        KeyCode[] firstChord;
        float readyAt, pressedAt;
        KeyCode pending, first;
        internal KeyCode Result { get; private set; }
        internal KeyCode[] Chord => chord.ToArray();
        internal string Prompt { get; private set; } = "Get ready…";
        internal bool Cancelled { get; private set; }

        internal RadioBindingCapture(int selected, float now, Func<KeyCode,bool> held)
        {
            device = selected;
            readyAt = now + Settle;
            deadline = now + 20f;
            foreach (var mod in Modifiers)
                if (held(mod)) preheldModifiers.Add(mod);
            foreach (var key in Keys)
                if (Allowed(key) && held(key)) blocked.Add(key);
        }

        // Unity reserves 20 consecutive button codes for each of 8 slots.
        internal static int Slot(KeyCode key)
        {
            int index = (int)key - (int)KeyCode.JoystickButton0;
            return index < 0 || (int)key > (int)KeyCode.Joystick8Button19 ? KeyboardMouse : index / 20;
        }

        // Generic Unity joystick key codes fire for the matching button on
        // every device. Distinct physical slots remain independent.
        internal static bool SameControl(KeyCode a, KeyCode b)
        {
            if (a == KeyCode.None || b == KeyCode.None) return false;
            if (a == b) return true;
            int x = Slot(a), y = Slot(b);
            return x >= 0 && y >= 0 && (x == Auto || y == Auto) &&
                   (int)a - x * 20 == (int)b - y * 20;
        }

        bool Allowed(KeyCode key)
        {
            if (key == KeyCode.None || key == KeyCode.Escape || Array.IndexOf(Modifiers,key) >= 0) return false;
            return device == Auto || device == Slot(key);
        }

        internal void Poll(float now, bool focused, Func<KeyCode,bool> held, Func<KeyCode,bool> down)
        {
            if (Cancelled || Result != KeyCode.None) return;
            if (!focused || now >= deadline || down(KeyCode.Escape)) { Cancelled = true; return; }
            foreach (var mod in Modifiers)
                if (preheldModifiers.Contains(mod) && !held(mod)) preheldModifiers.Remove(mod);
            KeyCode pressed = KeyCode.None, generic = KeyCode.None;
            bool ambiguous = false;
            foreach (var key in Keys)
            {
                if (!Allowed(key)) continue;
                if (blocked.Contains(key))
                {
                    if (!held(key)) blocked.Remove(key);
                    continue;
                }
                if (!down(key)) continue;
                if (now < readyAt) { blocked.Add(key); continue; }
                if (Slot(key) == Auto)
                {
                    if (generic != KeyCode.None && generic != key) ambiguous = true;
                    generic = key;
                }
                else
                {
                    if (pressed != KeyCode.None && pressed != key) ambiguous = true;
                    pressed = key;
                }
            }
            if (now < readyAt) return;
            if (pressed == KeyCode.None) pressed = generic;
            else if (generic != KeyCode.None &&
                (Slot(pressed) <= 0 || (int)pressed - Slot(pressed)*20 != (int)generic)) ambiguous = true;

            // A driver may report the all-device alias and its physical
            // slot on successive frames of one press. Keep the specific key.
            if (!ambiguous && pending != pressed && SameControl(pending, pressed) && held(pending))
            {
                if (Slot(pressed) > 0) pending = pressed;
                pressed = pending;
            }
            if (ambiguous || (pending != KeyCode.None && pressed != KeyCode.None && pressed != pending))
            {
                pending = first = KeyCode.None;
                readyAt = now + RepeatGap;
                Prompt = "Multiple inputs. Retry";
                return;
            }
            if (pending == KeyCode.None)
            {
                if (pressed == KeyCode.None)
                {
                    if (first == KeyCode.None) Prompt = device > 0 ? "Press a button" : "Press a control";
                    return;
                }
                pending = pressed;
                pressedAt = now;
                chord.Clear();
                foreach (var mod in Modifiers)
                    if (!preheldModifiers.Contains(mod) && held(mod)) chord.Add(mod);
                Prompt = "Release control";
            }
            if (held(pending)) return;
            var released = pending;
            pending = KeyCode.None;
            if (Slot(released) != KeyboardMouse)
            {
                if (now - pressedAt < MinimumHold)
                {
                    Prompt = first == KeyCode.None ? "Try a longer press" : "Repeat " + first;
                    return;
                }
                if (first != released || firstChord == null || !System.Linq.Enumerable.SequenceEqual(firstChord, chord))
                {
                    first = released;
                    firstChord = chord.ToArray();
                    readyAt = now + RepeatGap;
                    Prompt = "Repeat " + first;
                    return;
                }
            }
            Result = released;
        }
    }
}
