using System;
using System.Collections.Generic;

namespace Overwatch.Game
{
    // Custom DirectInput data format: 128 bytes of digital buttons followed by
    // four 32-bit POV angles in hundredths of a degree. No axes are registered.
    internal sealed class DirectState
    {
        internal const int Bytes = 144;
        internal readonly Guid Id;
        internal readonly string Name;
        readonly bool[] held = new bool[DirectBinding.Controls];
        readonly bool[] pressed = new bool[DirectBinding.Controls];
        readonly bool[] blocked = new bool[DirectBinding.Controls];
        internal bool Online { get; private set; }
        internal DirectState(Guid id,string name){ Id=id; Name=name; }
        internal bool Active(int code, bool edge) => Online && code >= 0 && code < held.Length &&
            (edge ? pressed[code] : held[code]);
        internal void Lost() { Online=false; }
        void Set(int code,bool signal)
        {
            // A button already held at connection, reacquisition, or a focus
            // change must be released before it can open the mic.
            if (!Online) blocked[code] = signal;
            if (!signal) blocked[code] = false;
            bool next = signal && !blocked[code];
            pressed[code] = next && !held[code];
            held[code] = next;
        }
        internal void Update(byte[] bytes,int hatCount)
        {
            if(bytes == null || bytes.Length != Bytes){Lost();return;}
            for (int i=0;i<128;i++) Set(i,(bytes[i] & 0x80)!=0);
            for (int h=0;h<4;h++)
            {
                uint angle = BitConverter.ToUInt32(bytes,128+4*h);
                int direction = h < hatCount && angle < 36000 ? ((int)angle+2250)/4500 % 8 : -1;
                for(int d=0;d<8;d++) Set(128+h*8+d,d==direction);
            }
            Online=true;
        }
    }

    internal sealed class DirectPicker
    {
        internal sealed class Row
        {
            internal DirectBinding Binding;
            internal string DeviceName;
            internal int Count;
            internal float Since = float.PositiveInfinity;
            internal bool Held(float now) => now-Since>=.25f;
        }
        internal readonly List<Row> Rows = new List<Row>();
        internal void Update(IReadOnlyList<DirectState> devices,float now)
        {
            foreach(var row in Rows)
                if (!Read(devices,row.Binding,false)) row.Since=float.PositiveInfinity;
            foreach(var state in devices)
            {
                for(int n=0;n<DirectBinding.Controls;n++)
                {
                    if(!state.Active(n,true)) continue;
                    Row found = null;
                    foreach(var row in Rows)
                        if(row.Binding.Device==state.Id && row.Binding.Code==n){found=row;break;}
                    if(found==null)
                    {
                        found=new Row{Binding=new DirectBinding(state.Id,n),DeviceName=state.Name};
                        Rows.Add(found);
                    }
                    found.Count++;
                    found.Since=now;
                }
            }
        }
        internal static bool Read(IReadOnlyList<DirectState> devices,DirectBinding key,bool edge)
        {
            for(int i=0;i<devices.Count;i++) if(devices[i].Id==key.Device)return devices[i].Active(key.Code,edge);
            return false;
        }
        internal DirectBinding Pick(IReadOnlyList<DirectState> devices,Row row)
        {
            if (row == null || !Rows.Contains(row)) return null;
            foreach(var state in devices) if (state.Id == row.Binding.Device && state.Online) return row.Binding;
            return null;
        }
    }
}
