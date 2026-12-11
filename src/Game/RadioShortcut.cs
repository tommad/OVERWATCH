using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
namespace RadioChatter.Game {
 internal static class RadioShortcut {
  // HOTAS software can hold an unrelated modifier. Require configured modifiers,
  // but do not reject the radio key solely because another modifier is also held.
  internal static bool Down(KeyboardShortcut shortcut){
   if(!Application.isFocused||shortcut.MainKey==KeyCode.None||!UnityInput.Current.GetKeyDown(shortcut.MainKey))return false;
   foreach(var modifier in shortcut.Modifiers)if(!UnityInput.Current.GetKey(modifier))return false;
   return true;
  }
 }
}
