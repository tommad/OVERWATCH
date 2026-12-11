using System;
using RadioChatter.Speech;
namespace RadioChatter.Audio{
 internal static class TerminalRadioBurst{
  internal static float[] Build(float[] tail,int rate,Func<ClipData,ClipData> worker){
   var raw=GroundCombatBed.DeathCutoff(new float[0],rate);var clip=new ClipData{SampleRate=rate,Samples=raw,NativeRadioColor=true};
   var processed=worker==null?clip:worker(clip);var output=processed.Samples;double peak=0;foreach(float s in output)peak=Math.Max(peak,Math.Abs(s));
   double gain=.82/Math.Max(.001,peak);int overlap=(int)(rate*.09);
   for(int i=0;i<output.Length;i++){double voice=i<tail.Length&&i<overlap?tail[i]*(1-i/(double)overlap):0;output[i]=(float)Math.Max(-.95,Math.Min(.95,output[i]*gain+voice));}
   return output;
  }
 }
}
