using RadioChatter.Comms;
namespace RadioChatter.Audio{
 internal static class RadioReceiveMix{
  internal static float MonitoredGain=.35f;
  internal static float PlayerVoiceGain()=>1f;
  internal static float WithPlayerPriority(float gain,bool playerSpeaking)=>playerSpeaking?System.Math.Min(gain,.35f):gain;
  internal static bool CanStart(RadioNet net,int occupied,float now,float nextStart)=>now>=nextStart&&(occupied&(1<<(int)net))==0;
  internal static int Rank(RadioNet selected,RadioRole role,RadioEventType type,int priority){
   if(type==RadioEventType.MissileThreat||type==RadioEventType.PlayerEjectionCall)return 4000+priority;
   return (RadioNetPolicy.For(role,type)==selected?3000:RadioNetPolicy.Direct(type)?2000:1000)+priority;
  }
  internal static float Gain(RadioNet selected,RadioRole role,RadioEventType type,bool selectedSpeaking){
   if(RadioNetPolicy.For(role,type)==selected||type==RadioEventType.MissileThreat)return 1f;
   if(!selectedSpeaking)return 1f;
   return MonitoredGain;
  }
  internal static bool IsForeground(RadioNet selected,RadioRole role,RadioEventType type,bool playing)=>playing&&RadioNetPolicy.For(role,type)==selected;
 }
}
