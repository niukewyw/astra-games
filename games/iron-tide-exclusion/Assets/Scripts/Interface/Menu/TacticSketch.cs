using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Symbols in the handbook are drawn at panel resolution in a 208 × 78 drafting area.</summary>
internal sealed class TacticSketch : VisualElement
{
    private readonly int topic;
    internal TacticSketch(int page)
    {
        topic=page;
        pickingMode=PickingMode.Ignore;
        AddToClassList("tactic-sketch");
        generateVisualContent+=Draw;
    }
    private void Draw(MeshGenerationContext context)
    {
        var p=context.painter2D;
        Color bright=new Color32(255,182,86,255),cool=new Color32(107,220,204,255),
            pale=new Color32(208,225,223,255),guide=new Color32(104,147,161,119);
        void Line(float x,float y,float u,float v,Color c,float w=2)=>HudInk.Stroke(p,x,y,u,v,c,w);
        void Ring(float x,float y,float r,Color c,float w=2)=>HudInk.Arc(p,x,y,r,0,2*Mathf.PI,c,w);
        void Arc(float x,float y,float r,float theta,float range,Color c)=>
            HudInk.Arc(p,x,y,r,(theta-range)*Mathf.Deg2Rad,2*range*Mathf.Deg2Rad,c,2);
        void Diamond(float x,float y,float r,Color c)
        {
            Line(x,y-r,x+r,y,c);Line(x+r,y,x,y+r,c);Line(x,y+r,x-r,y,c);Line(x-r,y,x,y-r,c);
        }
        void Arrow(float x,float y,float sign,Color c)
        {
            Line(x-9*sign,y-6,x,y,c);Line(x-9*sign,y+6,x,y,c);
        }
        for(int i=0;i<=10;i++)
            for(int j=0;j<=3;j++)HudInk.Bar(p,4+i*20,9+j*20,1.4f,1.4f,guide);
        switch(topic)
        {
            case 0:
                for(int n=0;n<3;n++)
                {
                    float x=38+65*n;
                    Diamond(x,39,19,n==1?bright:pale);
                    if(n==0){Line(x-8,39,x-2,45,cool,3);Line(x-2,45,x+8,32,cool,3);}
                    else Ring(x,39,7,n==1?bright:guide);
                    if(n>0){Line(x-43,39,x-22,39,cool);Arrow(x-23,39,1,cool);}
                }
                break;
            case 1:
                Line(20,10,187,10,guide);
                Line(70,9,70,37,pale,6);Line(70,37,127,37,pale,6);
                Ring(103,54,9,pale);Line(83,52,103,45,pale);Line(123,52,103,45,pale);
                Line(49,60,49,13,cool,3);Line(149,60,149,13,bright,3);
                Diamond(49,60,6,cool);Diamond(149,60,6,bright);Arrow(73,60,-1,cool);Arrow(127,60,1,bright);
                break;
            case 2:
                for(int j=0;j<3;j++){float x=79+41*j;Ring(x,39,14,pale);Ring(x,39,7,guide);}
                Line(11,32,45,32,cool,2);Line(11,46,45,46,cool,2);Line(28,39,192,39,bright,3);Arrow(192,39,1,bright);
                break;
            case 3:
                Line(22,65,188,65,guide);Line(42,17,92,45,pale,7);
                Line(96,35,84,55,bright,21);Line(77,56,95,66,pale,4);Ring(90,45,5,pale);
                for(int j=0;j<3;j++){Arc(99,65,22+j*19,-32,29,cool);Arc(73,66,17+j*11,213,25,cool);}
                break;
            case 4:
                Line(17,61,192,61,guide);
                for(int i=0;i<27;i++)
                {
                    float t=i/27f,x=23+t*155,y=57-42*4*t*(1-t);
                    if(i%2==0)Line(x,y,x+3,y-.5f*(1-2*t)*6,cool,2.5f);
                }
                Ring(22,57,6,pale);Diamond(178,57,7,bright);Line(164,56,58,56,bright);Arrow(58,56,-1,bright);
                break;
            case 5:
                Diamond(44,39,10,pale);Arc(44,39,44,0,43,cool);Arc(44,39,38,0,42,cool);
                Line(155,14,96,30,bright);Line(155,64,96,48,bright);Line(100,39,189,39,cool,2.7f);Arrow(189,39,1,cool);
                break;
            case 6:
                Diamond(73,39,6,pale);
                for(int i=0;i<4;i++){Arc(72,39,16+15*i,0,25,cool);Arc(72,39,16+15*i,180,25,cool);}
                Diamond(152,14,7,bright);Diamond(175,49,7,bright);break;
            default:
                Ring(105,39,29,guide);Ring(105,39,16,pale);Ring(105,39,6,bright);
                Diamond(65,39,8,bright);Diamond(145,39,8,bright);
                Line(32,39,52,39,cool);Arrow(52,39,1,cool);Line(178,39,158,39,cool);Arrow(158,39,-1,cool);break;
        }
    }
}
