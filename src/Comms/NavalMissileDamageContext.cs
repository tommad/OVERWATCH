namespace RadioChatter.Comms{
 internal static class NavalMissileDamageContext{
  internal struct State{internal uint Projectile,Owner;}
  [System.ThreadStatic]private static State _current;
  internal static State Current=>_current;
  internal static State Enter(uint projectile,uint owner){var previous=_current;_current=new State{Projectile=projectile,Owner=owner};return previous;}
  internal static void Restore(State previous){_current=previous;}
 }
}
