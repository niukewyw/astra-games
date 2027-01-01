#if UNITY_EDITOR || TIDE_QA
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class ProductMenuController
{
    private void CaptureMenu(string folder,string screen,HashSet<ulong> unique)
    {
        var image=ReviewRenderBudget.Read(out _,out _);
        try
        {
            Require(image && image.width==Screen.width && image.height==Screen.height,"backbuffer");
            CheckPanel();
            int min=255,max=0;
            ulong stamp=14695981039346656037UL;
            for(int y=1;y<54;++y)
            for(int x=1;x<96;++x)
            {
                Color32 pixel=image.GetPixel(x*image.width/96,y*image.height/54);
                int value=(pixel.r+pixel.g*2+pixel.b)/4;
                stamp=(stamp^(ulong)(uint)value)*1099511628211UL;
                min=Mathf.Min(value,min);
                max=Mathf.Max(value,max);
            }
            Require(max-min>34 && unique.Add(stamp),"blank or repeated output");
            File.WriteAllBytes(Path.Combine(folder,screen+".png"),image.EncodeToPNG());
        }
        finally {if(image)Destroy(image);}
    }

    private void CheckPanel()
    {
        var bounds=view.Root.worldBound;
        Require(bounds.width>0 && bounds.height>0,"empty panel");
        foreach(var item in view.Root.Query<Button>().ToList())
        {
            var rect=item.worldBound;
            Require(rect.width>0 && rect.height>0 && rect.xMin>=bounds.xMin-1 && rect.yMin>=bounds.yMin-1 &&
                rect.xMax<=bounds.xMax+1 && rect.yMax<=bounds.yMax+1,
                $"button outside viewport {item.name} button={rect} panel={bounds}");
        }
    }
}
#endif
