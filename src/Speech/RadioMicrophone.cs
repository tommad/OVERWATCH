using System;
using UnityEngine;

namespace Overwatch.Speech
{
    // The local check and the cockpit use the same Unity device and format.
    // Only the cockpit owns multiplayer and recognition delivery.
    internal sealed class RadioMicrophone : IDisposable
    {
        internal const string NoSamples = "Mic sent no samples. Check Windows input and permissions.";
        internal const string Quiet = "Mic is quiet. Check mute and Windows input level.";
        internal const string ReadFailed = "Mic data unavailable. Reconnect and select the input again.";
        internal const string Short = "PTT too short. Hold while speaking, then release.";
        internal const string Missing = "Selected mic missing. Choose an input in Voice & controls.";
        internal const string Failed = "Mic could not start. Check desktop app microphone access.";
        static RadioMicrophone owner;
        // A Bluetooth device can accept Start yet never advance its cursor.
        // Retry another supported rate only on the next user-initiated capture.
        static string stalledDevice;
        static int stalledRate;
        readonly string device;
        readonly int requestedRate;
        internal AudioClip Clip { get; private set; }
        internal int Position { get; private set; }
        internal bool Heard { get; private set; }
        internal int PeakDb { get; private set; } = -90;
        float[] window;
        float nextRead;
        int lastRead;

        RadioMicrophone(string name, AudioClip clip, int rate){device=name;Clip=clip;requestedRate=rate;}

        internal static string[] Devices()
        {
            try { return Microphone.devices ?? Array.Empty<string>(); }
            catch { return Array.Empty<string>(); }
        }

        internal static bool Open(string selected,int seconds,out RadioMicrophone input,out string reason)
        {
            input=null;
            if(owner!=null){reason="Mic busy. Release PTT or stop the mic test.";return false;}
            var devices=Devices();
            if(devices.Length==0){reason="No mic detected. Check Windows microphone access.";return false;}
            // Preserve the exact Unity device name, including non-ASCII characters.
            string name=string.IsNullOrWhiteSpace(selected) ? null : selected;
            if(name!=null && Array.IndexOf(devices,name)<0){reason=Missing;return false;}
            int low=0,high=0;
            try { Microphone.GetDeviceCaps(name,out low,out high); }
            catch { low=high=0; } // Some backends supply no format information.
            int min=Math.Max(8000,low),max=high>0?Math.Min(high,48000):48000;
            if(min>max){reason="Choose an input supporting 8 to 48 kHz.";return false;}
            int preferred=Math.Min(max,Math.Max(min,16000));
            var rates=new System.Collections.Generic.List<int>{preferred};
            foreach(int rate in new[]{48000,44100})
                if(rate!=preferred && rate>=min && rate<=max)rates.Add(rate);
            if(stalledDevice==name && rates.Remove(stalledRate))rates.Add(stalledRate);
            foreach(int rate in rates)
            {
                AudioClip clip;
                try { clip=Microphone.Start(name,false,seconds+1,rate); }
                catch { continue; }
                if(clip==null)continue;
                input=owner=new RadioMicrophone(name,clip,rate);
                reason=null;
                return true;
            }
            reason=Failed;
            return false;
        }

        // The clip is non-looping. Only use frames actually reported by Unity.
        internal int Poll()
        {
            int current=Microphone.GetPosition(device);
            if(current>Position)Position=Math.Min(current,Clip.samples);
            return Position;
        }

        // Sample a short window for the live indicator. The complete clip is
        // checked separately on release so a missed window cannot drop speech.
        internal void Meter(float now)
        {
            if(now<nextRead)return;
            nextRead=now+.1f;
            if(Position==lastRead){PeakDb=-90;return;}
            int frames=Math.Max(1,Clip.frequency/20);
            if(Position<frames)return;
            if(window==null)window=new float[checked(frames*Clip.channels)];
            if(!Clip.GetData(window,Position-frames))return;
            lastRead=Position;
            Heard|=Audible(window,out float peak);
            PeakDb=(int)Math.Round(20*Math.Log10(Math.Max(.000032,peak)));
        }

        internal static bool Audible(float[] audio,out float peak)
        {
            double power=0;peak=0;
            foreach(float sample in audio)
            {
                if(float.IsNaN(sample)||float.IsInfinity(sample))continue;
                power+=(double)sample*sample;peak=Math.Max(peak,Math.Abs(sample));
            }
            return peak>=.006f||Math.Sqrt(power/Math.Max(1,audio.Length))>=.0008;
        }

        internal string Read(float seconds,out float[] audio)
        {
            audio=null;
            if(Position==0)
            {
                if(seconds<.35f)return Short;
                if(seconds>=1){stalledDevice=device;stalledRate=requestedRate;}
                return NoSamples;
            }
            if(Position<.35f*Clip.frequency)return Short;
            var samples=new float[checked(Position*Clip.channels)];
            if(!Clip.GetData(samples,0))return ReadFailed;
            if(!Audible(samples,out _))return Quiet;
            audio=samples;
            return null;
        }

        public void Dispose()
        {
            if(owner!=this)return;
            owner=null;
            try { Microphone.End(device); } catch(Exception) { }
            if(Clip!=null)UnityEngine.Object.Destroy(Clip);
            Clip=null;window=null;
        }
    }
}
