using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace RadioChatter.Speech {
 // A non-inherited anonymous job limits crash cleanup to our interpreter tree.
 internal sealed class BrainProcessJob:IDisposable {
  sealed class JobHandle:SafeHandleZeroOrMinusOneIsInvalid {
   internal JobHandle(IntPtr handle):base(true){SetHandle(handle);}
   protected override bool ReleaseHandle()=>CloseHandle(handle);
  }
  readonly JobHandle _handle;
  BrainProcessJob(JobHandle handle){_handle=handle;}
  [StructLayout(LayoutKind.Sequential)]struct BasicLimits {
   internal long ProcessTime,JobTime;internal uint Flags;internal UIntPtr MinimumWorkingSet,MaximumWorkingSet;internal uint ActiveProcessLimit;internal UIntPtr Affinity;internal uint PriorityClass,SchedulingClass;
  }
  [StructLayout(LayoutKind.Sequential)]struct IoCounters {internal ulong ReadOperations,WriteOperations,OtherOperations,ReadBytes,WriteBytes,OtherBytes;}
  [StructLayout(LayoutKind.Sequential)]struct ExtendedLimits {internal BasicLimits Basic;internal IoCounters Io;internal UIntPtr ProcessMemory,JobMemory,PeakProcessMemory,PeakJobMemory;}
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr CreateJobObjectW(IntPtr security,string name);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetInformationJobObject(JobHandle job,int kind,ref ExtendedLimits info,uint length);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool AssignProcessToJobObject(JobHandle job,IntPtr process);
  [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
  internal static bool TryAttach(Process child,out BrainProcessJob ownership,out string error) {
   ownership=null;error=null;
   if(Environment.OSVersion.Platform!=PlatformID.Win32NT){error="Windows process ownership is unavailable";return false;}
   var handle=new JobHandle(CreateJobObjectW(IntPtr.Zero,null));
   if(handle.IsInvalid){error="CreateJobObject error "+Marshal.GetLastWin32Error();handle.Dispose();return false;}
   try {
    var limits=new ExtendedLimits();limits.Basic.Flags=0x2000;
    if(!SetInformationJobObject(handle,9,ref limits,(uint)Marshal.SizeOf(typeof(ExtendedLimits)))){error="SetInformationJobObject error "+Marshal.GetLastWin32Error();return false;}
    if(child==null||child.HasExited){error="Interpreter exited before ownership was established";return false;}
    if(!AssignProcessToJobObject(handle,child.Handle)){error="AssignProcessToJobObject error "+Marshal.GetLastWin32Error();return false;}
    ownership=new BrainProcessJob(handle);handle=null;return true;
   }catch(Exception ex){error="Process ownership: "+ex.GetType().Name;return false;}
   finally{handle?.Dispose();}
  }
  public void Dispose(){_handle.Dispose();}
 }
}
