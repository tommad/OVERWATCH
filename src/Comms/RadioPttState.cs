namespace Overwatch.Comms {
 // One PTT source and one net remain latched until that source is released.
 internal sealed class RadioPttState {
  bool _active, _awaitRelease;
  internal bool AirOverride{get;private set;}
  internal RadioNet Net{get;private set;}
  internal bool Update(bool selected,bool air,RadioNet tuned){
   if(!selected&&!air){_active=_awaitRelease=false;return false;}
   if(_awaitRelease)return false;
   if(_active){
    if(AirOverride?air:selected)return true;
    // A second key held across the release must not start an unintended
    // transmission on another net one frame later.
    _active=false;_awaitRelease=true;return false;
   }
   AirOverride=air;Net=air?RadioNet.Air:tuned;_active=true;return true;
  }
  internal void Reset(){_active=false;_awaitRelease=true;AirOverride=false;Net=RadioNet.Command;}
 }
}
