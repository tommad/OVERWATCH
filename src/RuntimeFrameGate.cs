namespace RadioChatter {
 // Both native-HUD fallback and plugin Update share one frame's input/audio work.
 internal sealed class RuntimeFrameGate {
  private bool _entered;
  private int _frame;
  internal bool TryEnter(int frame){if(_entered&&_frame==frame)return false;_entered=true;_frame=frame;return true;}
  internal void Reset(){_entered=false;}
 }
}
