using RadioChatter.Comms;
namespace RadioChatter.Audio {
 internal static class RadioHoldingPolicy {
  // A holding acknowledgement can answer a direct request; ambient updates must not
  // monopolize the net with standby clips when their live voice service is offline.
  internal static bool Allows(RadioEventType type)=>type==RadioEventType.VoiceCommandResponse||type==RadioEventType.RequestedPicture||type==RadioEventType.CounterBatteryControl;
 }
}
