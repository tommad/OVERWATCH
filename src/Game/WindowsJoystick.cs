using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Overwatch.Game
{
    // Windows SDK dinput.h, IDirectInput8W / IDirectInputDevice8W. Exclusive
    // access and background input are deliberately unsupported. All native
    // pointers are owned and released on the game's main thread.
    internal sealed class WindowsJoystick : IDisposable
    {
        [DllImport("dinput8.dll", ExactSpelling=true)]
        static extern int DirectInput8Create(IntPtr instance,uint version,ref Guid iid,out IntPtr result,IntPtr outer);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int Visit(IntPtr device,IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int Enumerate(IntPtr api,uint type,Visit callback,IntPtr data,uint flags);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int Create(IntPtr api,ref Guid id,out IntPtr device,IntPtr outer);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int Call(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int Data(IntPtr self,IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int Cooperate(IntPtr self,IntPtr window,uint flags);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int Read(IntPtr self,int size,IntPtr buffer);
        [StructLayout(LayoutKind.Sequential)]
        internal struct ObjectFormat { internal IntPtr Guid; internal uint Offset, Type, Flags; }
        [StructLayout(LayoutKind.Sequential)]
        internal struct DataFormat {
            internal uint Size, ObjectSize, Flags, Bytes, Count;
            internal IntPtr Objects;
        }
        static T Method<T>(IntPtr self,int slot) where T:class =>
            (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(self),slot*IntPtr.Size),typeof(T));
        static void Release(ref IntPtr self)
        {
            var obj=self;
            self=IntPtr.Zero;
            if(obj!=IntPtr.Zero) Method<Call>(obj,2)(obj);
        }
        static int Format(IntPtr device)
        {
            int size=Marshal.SizeOf(typeof(DataFormat)), item=Marshal.SizeOf(typeof(ObjectFormat));
            const int count=132;
            var buffer=Marshal.AllocHGlobal(size+item*count);
            try
            {
                var format=new DataFormat{Size=(uint)size,ObjectSize=(uint)item,Flags=1,
                    Bytes=DirectState.Bytes,Count=count,Objects=IntPtr.Add(buffer,size)};
                Marshal.StructureToPtr(format,buffer,false);
                for (int i=0;i<count;i++)
                {
                    bool hat=i>=128;
                    // DIDFT_OPTIONAL with explicit zero-based instance numbers.
                    // Button offsets remain fixed even when a report omits one.
                    uint instance=(uint)(hat?i-128:i);
                    var spec=new ObjectFormat{
                        Offset=hat?128u+4*instance:instance,
                        Type=0x80000000u|(instance<<8)|(hat?0x10u:0x0cu)
                    };
                    Marshal.StructureToPtr(spec,IntPtr.Add(format.Objects,i*item),false);
                }
                return Method<Data>(device,11)(device,buffer);
            }
            finally {Marshal.FreeHGlobal(buffer);}
        }

        sealed class Controller : IDisposable
        {
            internal readonly DirectState State;
            internal readonly int Buttons, Hats;
            readonly byte[] sample = new byte[DirectState.Bytes];
            readonly Call poll,acquire;
            readonly Read read;
            IntPtr device,buffer;
            internal Controller(IntPtr handle,Guid id,string name,int buttons,int hats)
            {
                device=handle;
                State=new DirectState(id,name);
                Buttons=buttons;Hats=hats;
                poll=Method<Call>(device,25);
                acquire=Method<Call>(device,7);
                read=Method<Read>(device,9);
                buffer=Marshal.AllocHGlobal(DirectState.Bytes);
            }
            internal bool Capture()
            {
                if(!State.Online && acquire(device)<0)return false;
                if(poll(device)<0 || read(device,DirectState.Bytes,buffer)<0){State.Lost();return false;}
                Marshal.Copy(buffer,sample,0,sample.Length);
                State.Update(sample,Hats);
                return true;
            }
            public void Dispose()
            {
                State.Lost();
                if(device!=IntPtr.Zero)Method<Call>(device,8)(device);
                Release(ref device);
                if(buffer!=IntPtr.Zero){Marshal.FreeHGlobal(buffer);buffer=IntPtr.Zero;}
            }
        }
        readonly List<Controller> open = new List<Controller>();
        readonly List<DirectState> states = new List<DirectState>();
        internal IReadOnlyList<DirectState> Devices => states;
        internal string Status {get; private set;}="Waiting for Windows controllers";
        internal bool Retry {get; private set;}
        internal IntPtr Window {get; private set;}
        IntPtr api;
        string lastError;
        int lastOnline=-1;

        internal static IntPtr GameWindow()
        {
            var handle=GetForegroundWindow();
            return handle!=IntPtr.Zero && GetWindowThreadProcessId(handle,out var pid)!=0 &&
                pid==GetCurrentProcessId()?handle:IntPtr.Zero;
        }
        static string Failure(string step,int code)=>step+" 0x"+code.ToString("X8");
        internal void Start(IntPtr window)
        {
            if(window==IntPtr.Zero)return;
            var iid=new Guid("BF798031-483A-4DA2-AA99-5D64ED369700");
            int result=DirectInput8Create(GetModuleHandle(null),0x800,ref iid,out var instance,IntPtr.Zero);
            if(result<0){Status=Failure("DirectInput unavailable",result);Retry=true;return;}
            Attach(instance,window);
        }
        internal void Attach(IntPtr instance,IntPtr window)
        {
            api=instance;
            Window=window;
            // DI8DEVCLASS_GAMECTRL and DIEDFL_ATTACHEDONLY. Never enumerate a keyboard or mouse.
            int result=Method<Enumerate>(api,4)(api,4,OnDevice,IntPtr.Zero,1);
            if(result<0)lastError=Failure("Controller scan",result);
            if(open.Count==0){Status=lastError??"No Windows game controllers found";Retry=true;}
        }
        int OnDevice(IntPtr info,IntPtr unused)
        {
            IntPtr device=IntPtr.Zero;
            try
            {
                // DIDEVICEINSTANCEW: dwSize, two GUIDs, type, two 260-WCHAR strings.
                if(info==IntPtr.Zero || Marshal.ReadInt32(info)<1080)return 1;
                Guid id=(Guid)Marshal.PtrToStructure(IntPtr.Add(info,4),typeof(Guid));
                if(id==Guid.Empty||states.Exists(x=>x.Id==id))return 1;
                string name=Marshal.PtrToStringUni(IntPtr.Add(info,40),260).Split('\0')[0].Trim();
                if(name.Length==0)name="Controller";
                int result=Method<Create>(api,3)(api,ref id,out device,IntPtr.Zero);
                if(result<0){lastError=Failure("Open",result);return 1;}
                int buttons,hats;
                IntPtr caps=Marshal.AllocHGlobal(44);
                try
                {
                    Marshal.WriteInt32(caps,44);
                    result=Method<Data>(device,3)(device,caps);
                    if(result<0){lastError=Failure("Capabilities",result);return 1;}
                    buttons=Math.Max(0,Math.Min(128,Marshal.ReadInt32(caps,16)));
                    hats=Math.Max(0,Math.Min(4,Marshal.ReadInt32(caps,20)));
                }finally{Marshal.FreeHGlobal(caps);}
                if(buttons==0&&hats==0)return 1;
                result=Format(device);
                if(result<0){lastError=Failure("Button format",result);return 1;}
                result=Method<Cooperate>(device,13)(device,Window,6); // NONEXCLUSIVE | FOREGROUND
                if(result<0){lastError=Failure("Foreground access",result);return 1;}
                var entry=new Controller(device,id,name,buttons,hats);
                device=IntPtr.Zero;
                open.Add(entry);
                states.Add(entry.State);
            }
            catch(Exception e){lastError="Controller setup "+e.GetType().Name;}
            finally {Release(ref device);}
            return 1;
        }
        internal void Tick()
        {
            if(open.Count==0)return;
            int online=0,buttons=0;
            foreach(var pad in open)
                if(pad.Capture()){online++;buttons=Math.Max(buttons,pad.Buttons);}
            if(online==lastOnline)return;
            lastOnline=online;
            Retry=online<open.Count;
            Status=online+" of "+open.Count+" controllers active   ·   Largest device has "+buttons+" buttons";
        }
        public void Dispose()
        {
            foreach(var pad in open)pad.Dispose();
            open.Clear();states.Clear();
            Release(ref api);
            Window=IntPtr.Zero;
        }
    }
}
