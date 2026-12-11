using UnityEngine;
using UnityEngine.UI;
namespace RadioChatter.Game
{
    // Deliberately NATO-inspired role cues, not a claim of full APP-6 symbology.
    internal sealed class FormationSymbolGraphic : MaskableGraphic
    {
        private FormationKind _kind;
        internal FormationKind Kind
        {
            get { return _kind; }
            set { if(_kind==value)return;_kind=value;SetVerticesDirty(); }
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();var r=rectTransform.rect;float w=r.width*.85f,h=r.height*.62f;
            var center=r.center;float t=Mathf.Max(.04f,Mathf.Min(w,h)*.09f);
            Vector2 a=center+new Vector2(-w*.5f,-h*.5f),b=center+new Vector2(w*.5f,-h*.5f),d=center+new Vector2(-w*.5f,h*.5f),e=center+new Vector2(w*.5f,h*.5f);
            Line(vh,a,b,t);Line(vh,b,e,t);Line(vh,e,d,t);Line(vh,d,a,t);
            if(Kind==FormationKind.Armor||Kind==FormationKind.Mechanized)
                for(int i=0;i<24;i++){float p=i*Mathf.PI*2/24,q=(i+1)*Mathf.PI*2/24;Line(vh,center+new Vector2(Mathf.Cos(p)*w*.29f,Mathf.Sin(p)*h*.26f),center+new Vector2(Mathf.Cos(q)*w*.29f,Mathf.Sin(q)*h*.26f),t*.8f);}
            if(Kind==FormationKind.Mechanized){Line(vh,a,e,t*.8f);Line(vh,b,d,t*.8f);}
            if(Kind==FormationKind.AirDefense){Line(vh,center+new Vector2(-w*.3f,-h*.2f),center+new Vector2(0,h*.3f),t);Line(vh,center+new Vector2(0,h*.3f),center+new Vector2(w*.3f,-h*.2f),t);}
            if(Kind==FormationKind.Support){Line(vh,center+new Vector2(-w*.25f,0),center+new Vector2(w*.25f,0),t);Line(vh,center+new Vector2(0,-h*.3f),center+new Vector2(0,h*.3f),t);}
        }
        private void Line(VertexHelper vh,Vector2 a,Vector2 b,float thickness)
        {
            var delta=b-a;if(delta.sqrMagnitude<.000001f)return;
            var n=new Vector2(-delta.y,delta.x).normalized*thickness*.5f;int i=vh.currentVertCount;
            vh.AddVert(a-n,color,Vector2.zero);vh.AddVert(a+n,color,Vector2.zero);vh.AddVert(b+n,color,Vector2.zero);vh.AddVert(b-n,color,Vector2.zero);
            vh.AddTriangle(i,i+1,i+2);vh.AddTriangle(i,i+2,i+3);
        }
    }
}
