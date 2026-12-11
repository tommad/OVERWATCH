using RadioChatter.Comms;
namespace RadioChatter.Audio {
 // A physical crew has one microphone even when its reports use different nets.
 internal static class RadioSpeakerPolicy {
  internal static bool Same(RadioRole a,uint subjectA,RadioRole b,uint subjectB){
   if(a!=b)return false;
   if(a==RadioRole.Awacs)return true;
   return a==RadioRole.Game&&subjectA!=0&&subjectA==subjectB;
  }
 }
}
