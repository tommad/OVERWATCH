using System.Threading;using UnityEngine;
namespace RadioChatter.Audio {
 internal sealed class ReceptionFilter:MonoBehaviour {
  float _quality=1,_strength=.65f;volatile ReceptionDsp _dsp;
  internal void Configure(float quality,float strength,float character,float distortion,float blend){_dsp=new ReceptionDsp(AudioSettings.outputSampleRate,GetInstanceID()&0x7fffffff,character,distortion,blend);Set(quality,strength);}
  internal void Set(float quality,float strength){Volatile.Write(ref _quality,quality);Volatile.Write(ref _strength,strength);}
  void OnAudioFilterRead(float[] data,int channels){var dsp=_dsp;if(dsp!=null)dsp.Process(data,channels,Volatile.Read(ref _quality),Volatile.Read(ref _strength));}
 }
}
