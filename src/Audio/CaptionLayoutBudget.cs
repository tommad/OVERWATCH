using System;
namespace RadioChatter.Audio {
 internal static class CaptionLayoutBudget {
  // Instructions own their space before any transient or monitored speech is considered.
  internal static int VisibleCards(float available,float promptHeight,float[] cards,float gap=7){
   if(float.IsNaN(available)||float.IsInfinity(available)||available<=0)return 0;
   float used=Math.Max(0,promptHeight);int count=0;
   foreach(float height in cards){float next=used+(used>0?gap:0)+Math.Max(0,height);if(next>available)break;used=next;count++;}return count;
  }
 }
}
