using System;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.Rendering;

/// <summary>Full-bleed F17 key art backed by a solid colour. The left margin absorbs extra ultrawide space.</summary>
internal sealed class MenuBackdrop : VisualElement
{
    private readonly VisualElement plate;
    internal MenuBackdrop(bool animated)
    {
        name="watch";
        pickingMode=PickingMode.Ignore;
        AddToClassList("watch-back");
        var texture=Resources.Load<Texture2D>("Watch");
        if(!texture) throw new InvalidOperationException("Missing F17 title artwork.");
        plate=MenuView.Box(this,"watch-art");
        plate.pickingMode=PickingMode.Ignore;
        plate.style.backgroundImage=new StyleBackground(texture);
        if(animated && !GameSettings.Current.reducedMotion &&
           SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
            plate.Add(new Rain());
        RegisterCallback<GeometryChangedEvent>(Fit);
        if(!animated)
        {
            var cover=MenuView.Box(this,"watch-cover");
            cover.pickingMode=PickingMode.Ignore;
        }
    }
    private void Fit(GeometryChangedEvent e)
    {
        var r=e.newRect;
        float width=Mathf.Clamp(r.width,r.height*1.777f,r.height*1.97f);
        float height=width*941/1672;
        plate.style.width=width;
        plate.style.height=height;
        plate.style.top=(r.height-height)*.29f;
        plate.style.left=(r.width-width)*(r.width<width?.49f:1);
    }

    // One clipped mesh for the fine wind-driven rain in the far plane. No additional
    // cameras, simulation objects, render textures, per-particle updates or global RNG.
    private sealed class Rain : VisualElement
    {
        private const int Count=86;
        public Rain()
        {
            pickingMode=PickingMode.Ignore;
            AddToClassList("watch-rain");
            generateVisualContent+=Draw;
            schedule.Execute(MarkDirtyRepaint).Every(40);
        }
        private void Draw(MeshGenerationContext context)
        {
            float w=contentRect.width,h=contentRect.height;
            if(w<=0 || h<=0)return;
            float seconds=(float)(Time.unscaledTimeAsDouble%1024);
            var batch=context.Allocate(Count*4,Count*6);
            for(int i=0;i<Count;++i)
            {
                float y=Mathf.Repeat(i*.38673f+seconds*(.69f+(i%7)*.07f),1f);
                float x=.31f+Mathf.Repeat(i*.6485f-y*.16f,.72f);
                float alpha=Mathf.SmoothStep(0,1,(x-.31f)*8);
                // Keep the figure and the foreground controls clear of the rain layer.
                if(x>.56f && x<.9f && y>.055f) alpha*=.15f;
                alpha*=Mathf.Clamp01(Mathf.Min(y,1-y)*9);
                var bright=new Color32(198,232,247,(byte)(alpha*(44+10*(i%6))));
                var dim=new Color32(141,224,242,0);
                float len=h*(.024f+.005f*(i%5)),xx=w*x,yy=h*y,dx=len*.255f;
                void Dot(float a,float b,Color32 tint) =>
                    batch.SetNextVertex(new Vertex { position=new Vector3(a,b,Vertex.nearZ),tint=tint });
                Dot(xx,yy,bright);Dot(xx+.84f,yy,bright);
                Dot(xx+dx,yy-len,dim);Dot(xx+dx+.84f,yy-len,dim);
                ushort k=(ushort)(4*i);
                batch.SetNextIndex(k);batch.SetNextIndex((ushort)(k+2));batch.SetNextIndex((ushort)(k+1));
                batch.SetNextIndex((ushort)(k+2));batch.SetNextIndex((ushort)(k+3));batch.SetNextIndex((ushort)(k+1));
            }
        }
    }
}
