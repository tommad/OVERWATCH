using System;
namespace RadioChatter.Audio {
 // Streaming extension of existing combat-radio coloration and squelch sound.
 // Static replaces speech during reception gaps; no added continuous hiss bed.
 internal sealed class ReceptionDsp {
  readonly int _rate;uint _random;int _next,_dropLength,_dropRemaining,_ramp;double _envelope,_burstGain;
  CombatRadioDsp.Filter _burstHigh,_burstLow;
  CombatRadioDsp.VoiceFilter _burstRadio;readonly double _radioBlend;
  readonly CombatRadioDsp.Filter[] _high=new CombatRadioDsp.Filter[8],_low=new CombatRadioDsp.Filter[8],_speaker=new CombatRadioDsp.Filter[8];
  internal int OccludedFrames{get;private set;}
  internal ReceptionDsp(int rate,int seed):this(rate,seed,.65f,.72f,.65f){}
  internal ReceptionDsp(int rate,int seed,float character,float distortion,float blend){
   _rate=Math.Max(8000,rate);_random=(uint)Math.Max(1,seed);_next=(int)(_rate*(.25+Random()*.9));_ramp=Math.Max(1,(int)(_rate*.012));
   // Squelch texture passes through the same streaming radio chain as speech.
   _burstRadio=new CombatRadioDsp.VoiceFilter(_rate,character,distortion);_radioBlend=Math.Max(0,Math.Min(1,blend));
   _burstHigh=CombatRadioDsp.Filter.Create(700,_rate,true);_burstLow=CombatRadioDsp.Filter.Create(3800,_rate,false);
   for(int i=0;i<8;i++){_high[i]=CombatRadioDsp.Filter.Create(650,_rate,true);_low[i]=CombatRadioDsp.Filter.Create(2000,_rate,false);_speaker[i]=CombatRadioDsp.Filter.Peak(1550,_rate,9);}
  }
  double Random(){_random^=_random<<13;_random^=_random>>17;_random^=_random<<5;return _random/(double)uint.MaxValue;}
  internal void Process(float[] data,int channels,float quality,float strength){
   if(data==null||channels<1||channels>8)return;
   double user=float.IsNaN(strength)||float.IsInfinity(strength)?0:Math.Max(0,Math.Min(1,strength));
   double amount=(1-RadioChatter.Game.ReceptionPolicy.Clamp(quality))*user;if(amount<.0001)return;
   for(int i=0;i<data.Length;i+=channels){
    if(_next--<=0&&amount>.08){
     // Uneven short/long bursts, clustered interruptions and longer clear stretches.
     _dropLength=Math.Max(_ramp*3,(int)(_rate*(.08+amount*(.12+Random()*.65))));
     _dropRemaining=_dropLength;double spacing=Random();
     _next=_dropLength+(int)(_rate*(.12+spacing*spacing*2.6+(1-amount)*.15));
     _burstGain=.65+Random()*.7;
    }
    double gate=0;if(_dropRemaining>0){int elapsed=_dropLength-_dropRemaining;gate=Math.Max(0,Math.Min(1,Math.Min(elapsed/(double)_ramp,_dropRemaining/(double)_ramp)));_dropRemaining--;}
    double loss=gate*Math.Min(1,amount*2.5);if(loss>=.999)OccludedFrames++;
    double dryBurst=_burstLow.Next(_burstHigh.Next(Random()*2-1));
    double burst=dryBurst*(1-_radioBlend)+_burstRadio.Next(dryBurst)*_radioBlend;double frame=0,drive=2+amount*4;
    for(int c=0;c<channels&&i+c<data.Length;c++){
     double x=data[i+c];if(double.IsNaN(x)||double.IsInfinity(x))x=0;frame=Math.Max(frame,Math.Abs(x));
     double filtered=_speaker[c].Next(_low[c].Next(_high[c].Next(x)));
     double radio=Math.Tanh(filtered*drive)/drive;double color=amount*.12;
     double voice=x*(1-color)+radio*color;
     double squelch=burst*Math.Max(.06,_envelope*.9)*Math.Min(1,amount*2)*gate*_burstGain;
     data[i+c]=(float)Math.Max(-.98,Math.Min(.98,voice*(1-loss)+squelch));
    }
    _envelope=Math.Max(frame,_envelope*.9995);
   }
  }
 }
}
