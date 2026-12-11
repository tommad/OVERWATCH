using UnityEngine;
using UnityEngine.UI;
namespace RadioChatter.Game {
    // Fixed-size map brackets matching the HUD target cue, without a target circle.
    internal sealed class AssignedTrackGraphic : MaskableGraphic {
        protected override void OnPopulateMesh(VertexHelper vh) {
            vh.Clear();foreach(int x in new[]{-1,1})foreach(int y in new[]{-1,1}) {
                Bar(vh,x>0?3:-9,y*9-1,6,2);Bar(vh,x*9-1,y>0?3:-9,2,6);
            }
        }
        private void Bar(VertexHelper vh,float x,float y,float w,float h) {
            int i=vh.currentVertCount;vh.AddVert(new Vector3(x,y,0),color,Vector2.zero);vh.AddVert(new Vector3(x+w,y,0),color,Vector2.zero);
            vh.AddVert(new Vector3(x+w,y+h,0),color,Vector2.zero);vh.AddVert(new Vector3(x,y+h,0),color,Vector2.zero);vh.AddTriangle(i,i+1,i+2);vh.AddTriangle(i,i+2,i+3);
        }
    }
}
