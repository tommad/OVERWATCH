using System;
using System.Collections.Generic;
using System.Linq;
using Overwatch.Comms;
namespace Overwatch.Audio
{
    public static class VoiceOrderingTests
    {
        static int checks;
        static void Check(bool pass,string name){if(!pass)throw new Exception(name);checks++;Console.WriteLine("PASS "+name);}
        static MpVoiceFrame Packet(uint sequence,bool end=false,string station="Opal")=>new MpVoiceFrame{Owner=1,Burst=1,Sequence=sequence,Net=RadioNet.Tower,Station=station,End=end,Samples=end?new byte[0]:new[]{(byte)sequence}};
        public static string Run()
        {
            var receiver=new MpVoiceReorderBuffer();var audio=new List<byte[]>();
            Check(receiver.Push(Packet(4,true),0),"An end marker may arrive before its voice packets");
            receiver.Push(Packet(2),.01f);receiver.Push(Packet(1),.02f);receiver.Push(Packet(3),.03f);receiver.Drain(.04f,10,audio.Add);
            Check(audio.Select(frame=>frame[0]).SequenceEqual(new byte[]{1,2,3})&&receiver.Finished,"Reordered voice is delivered in order with its final word intact");
            receiver=new MpVoiceReorderBuffer();audio.Clear();receiver.Push(Packet(1),0);receiver.Push(Packet(3),.01f);receiver.Push(Packet(4,true),.02f);
            receiver.Drain(.03f,10,audio.Add);Check(audio.Count==1&&!receiver.Finished,"An interior gap waits for late audio");
            receiver.Drain(.3f,10,audio.Add);Check(audio.Count==3&&audio[1].Length==640&&audio[1].All(value=>value==255)&&audio[2][0]==3&&receiver.Finished,"Permanent packet loss preserves the timing of subsequent words");
            receiver=new MpVoiceReorderBuffer();audio.Clear();receiver.Push(Packet(256,true),0);receiver.Drain(.3f,10,audio.Add);
            Check(receiver.Finished&&audio.Count==0,"An entirely lost burst cannot hold receive audio open with empty filler");
            var floor=new MpVoiceFloor();
            Check(floor.Admit(1,1,Packet(1),0)&&floor.Admit(1,2,Packet(1,false,"South Boscali"),0),"Separate Tower stations allow simultaneous human transmitters");
            Check(!floor.Admit(1,3,Packet(2,false,"opal"),.01f),"The same Tower station still has one voice floor");
            Check(floor.Admit(1,1,Packet(4,true),.02f)&&floor.Admit(1,1,Packet(3),.03f),"End-first transport retains the voice reorder window");
            Check(!floor.Admit(1,1,Packet(2),.4f),"An expired burst cannot reopen playback through a late packet");
            floor.Reset();receiver=new MpVoiceReorderBuffer();audio.Clear();
            foreach(uint n in new uint[]{1,3}){
                Check(floor.Admit(1,1,Packet(n),0)&&receiver.Push(Packet(n),0),"admit speech before contradictory end "+n);
            }
            Check(!floor.Admit(1,1,Packet(2,true),.01f),"host rejects an end before audio already accepted");
            Check(!receiver.Push(Packet(2,true),.01f),"listener rejects an end before audio already accepted");
            Check(floor.Admit(1,1,Packet(2),.02f)&&receiver.Push(Packet(2),.02f),"rejected end does not consume the missing packet");
            Check(receiver.Push(Packet(4,true),.03f)&&!receiver.Push(Packet(4,true),.04f),"duplicate end cannot extend jitter window");
            receiver.Drain(.05f,10,audio.Add);
            Check(receiver.Finished&&receiver.Count==0&&audio.Last()[0]==3,"complete voice after conflicting end");
            return checks+" voice ordering and station checks passed";
        }
    }
}
