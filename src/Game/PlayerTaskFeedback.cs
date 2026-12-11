using System;
namespace RadioChatter.Game {
 // A small local status line. It never infers that queued audio was heard.
 internal static class PlayerTaskFeedback {
  internal static string Text {get;private set;}
  internal static void Set(string text){Text=string.IsNullOrWhiteSpace(text)?null:RadioHudView.Clean(text,70);}
  internal static void Clear(){Text=null;}
 }
}
