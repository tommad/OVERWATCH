using System;
using System.Collections.Generic;
namespace RadioChatter.Game
{
    // All coordinates are in the canvas plane, independent of map zoom/rotation.
    internal sealed class TacticalLabelLayout
    {
        private struct Bounds { internal float X,Y,W,H; }
        private readonly List<Bounds> _occupied=new List<Bounds>();
        internal void Clear(){_occupied.Clear();}
        internal bool Reserve(float x,float y,float width,float height,bool required=false)
        {
            if(float.IsNaN(x)||float.IsNaN(y)||float.IsInfinity(x)||float.IsInfinity(y))return false;
            if(!required)foreach(var other in _occupied)
                if(Math.Abs(x-other.X)<(width+other.W)*.5f && Math.Abs(y-other.Y)<(height+other.H)*.5f)return false;
            _occupied.Add(new Bounds{X=x,Y=y,W=width,H=height});return true;
        }
    }
}
