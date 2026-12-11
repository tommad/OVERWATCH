namespace RadioChatter.Comms {
 // One PTT source and one net remain latched until that source is released.
 internal sealed class RadioPttState {
  bool _active;internal bool AirOverride{get;private set;}internal RadioNet Net{get;private set;}
  internal bool Update(bool selected,bool air,RadioNet tuned){if(_active){if(AirOverride?air:selected)return true;_active=false;return false;}if(!selected&&!air)return false;AirOverride=air;Net=air?RadioNet.Air:tuned;_active=true;return true;}
  internal void Reset(){_active=false;AirOverride=false;Net=RadioNet.Command;}
 }
}
