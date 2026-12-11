namespace RadioChatter.Game{
 internal static class CounterBatterySearchVisual{
  internal static bool Active;
  internal static GPos Position;
  internal static float Radius;
  internal static void Set(bool active,GPos position,float radius){Active=active;Position=position;Radius=radius;}
  internal static void Clear(){Active=false;Radius=0;}
 }
}
