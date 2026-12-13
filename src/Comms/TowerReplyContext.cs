namespace RadioChatter.Comms
{
    // Short context only for answering an approach exchange. No general permission
    // to turn unaddressed microphone speech into a tower or AWACS command.
    internal sealed class TowerReplyContext
    {
        private bool _active;
        private int _aircraft;
        private float _until;
        private string _callsign;
        internal void Expect(int aircraft,float now,string callsign){_active=true;_aircraft=aircraft;_until=now+90f;_callsign=callsign;}
        internal void Clear(){_active=false;}
        internal bool IsCurrent(int aircraft,float now)=>_active&&_aircraft==aircraft&&now<=_until;
        internal bool TryResolve(ref VoiceIntent intent,string text,int aircraft,float now)
        {
            if(!_active)return false;
            if(aircraft!=_aircraft||now>_until){Clear();return false;}
            if(!intent.CallsignSpoken||!VoiceIntentParser.ContainsSpokenCallsign(text,_callsign)||intent.Station==VoiceStation.Awacs||VoiceIntentParser.IsGroundAddress(text))return false;
            string normalized=SpeechText.Normalize(text);
            bool ready=SpeechText.IndexOfWord(normalized,"ready")>=0||SpeechText.IndexOfWord(normalized,"on final")>=0||
                SpeechText.IndexOfWord(normalized,"short final")>=0||SpeechText.IndexOfWord(normalized,"turning final")>=0;
            if(!ready||(intent.Kind!=VoiceIntentKind.RequestLanding&&intent.Kind!=VoiceIntentKind.RequestApproach))return false;
            intent.Station=VoiceStation.Tower;intent.StationAddressed=true;intent.Kind=VoiceIntentKind.RequestLanding;
            Clear();return true;
        }
    }
}
