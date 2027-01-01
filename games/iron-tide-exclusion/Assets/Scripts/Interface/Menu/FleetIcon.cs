using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Menu symbols share a 32-unit drawing grid. Text is always a separate localized label.</summary>
internal sealed class FleetIcon : VisualElement
{
    private readonly string symbol;
    internal FleetIcon(string value)
    {
        symbol=value;
        pickingMode=PickingMode.Ignore;
        AddToClassList("fleet-icon");
        generateVisualContent+=Trace;
    }

    private void Trace(MeshGenerationContext canvas)
    {
        float s=Mathf.Min(contentRect.width,contentRect.height)/32;
        if(s<=0)return;
        var p=canvas.painter2D;
        p.strokeColor=p.fillColor=resolvedStyle.color;
        p.lineWidth=2.25f*s;
        p.lineCap=LineCap.Round;
        p.lineJoin=LineJoin.Round;
        void Line(params float[] xy)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(xy[0],xy[1])*s);
            for(int n=2;n<xy.Length;n+=2)p.LineTo(new Vector2(xy[n],xy[n+1])*s);
            p.Stroke();
        }
        void Circle(float x,float y,float r)
        {
            p.BeginPath();
            p.Arc(new Vector2(x,y)*s,r*s,0,360);
            p.Stroke();
        }
        void Spokes(float from,float to,int count)
        {
            for(int n=0;n<count;n++)
            {
                var a=new Vector2(Mathf.Cos(Mathf.PI*2*n/count),Mathf.Sin(Mathf.PI*2*n/count));
                Line(16+from*a.x,16+from*a.y,16+to*a.x,16+to*a.y);
            }
        }
        switch(symbol)
        {
            case "deploy":
            case "map":
                Line(3,8,11,4,21,8,29,4,29,24,21,28,11,24,3,28,3,8);
                Line(11,4,11,24); Line(21,8,21,28); break;
            case "inspect":
                Line(3,13,8,13,11,10,23,10,23,16,17,17,12,17,8,17,4,21,3,21,3,13);
                Line(12,17,10,22);Line(16,17,18,22,21,22,19,17);
                Line(15,10,15,7,19,7,19,10);Line(23,13,29,13);break;
            case "exhibit":
                Line(16,3,28,10,28,22,16,29,4,22,4,10,16,3);
                Line(4,10,16,17,28,10);Line(16,17,16,29);Line(10,7,22,13);break;
            case "guide":
                Line(16,9,10,6,3,6,3,25,10,25,16,28,22,25,29,25,29,6,22,6,16,9,16,28);
                Line(7,12,11,13);Line(7,17,11,18);break;
            case "scores":
                Line(4,26,4,17,9,17,9,26,4,26);
                Line(13.5f,26,13.5f,6,18.5f,6,18.5f,26,13.5f,26);
                Line(23,26,23,12,28,12,28,26,23,26);break;
            case "settings":
                Circle(16,16,10.2f);Circle(16,16,4.5f);p.lineWidth=3.6f*s;Spokes(10,12.7f,8);break;
            case "quit":
                p.BeginPath();p.Arc(new Vector2(16,17)*s,11*s,-56,236);p.Stroke();
                Line(16,3,16,16);break;
            case "home":
                Line(3,15,16,4,29,15);Line(7,13,7,27,13,27,13,19,19,19,19,27,25,27,25,13);break;
            case "launch":
            case "resume":
            case "forward":
                Line(10,5,22,16,10,27);break;
            case "back": Line(13,6,3,16,13,26);Line(4,16,29,16);break;
            case "retry":
                p.BeginPath();p.Arc(new Vector2(16,16)*s,11*s,198,510);p.Stroke();Line(4,5,5,14,13,11);break;
            case "check": Line(4,16,13,24,28,7);break;
            case "change":
                Line(3,10,28,10,22,4);Line(29,22,4,22,10,28);break;
            case "survival":
                for(int i=0;i<3;i++)Line(3,12+7*i,16,5+7*i,29,12+7*i);break;
            case "control":
                Line(6,28,6,4,26,4,22,11,26,17,6,17);Line(3,28,13,28);break;
            case "clock":
                Circle(16,17,11);Line(16,10,16,17,20,20);Line(13,2,19,2);break;
            case "shield":
                Line(4,8,16,3,28,8,26,20,16,29,6,20,4,8);Line(11,15,15,19,22,12);break;
            case "warning":
                Line(3,27,16,4,29,27,3,27);Line(16,13,16,19);Line(16,23,16,23.2f);break;
            case "record":
                Line(9,4,9,12,11,17,16,21,21,17,23,12,23,4,9,4);Line(16,21,16,27);Line(10,28,22,28);
                Line(9,7,3,7,4,13,11,17);Line(23,7,29,7,28,13,21,17);break;
            default:
                Circle(16,16,10);Circle(16,16,2.5f);Spokes(8,14,4);break;
        }
    }
}
