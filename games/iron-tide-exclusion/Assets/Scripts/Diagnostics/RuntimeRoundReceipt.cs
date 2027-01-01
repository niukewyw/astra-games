#if TIDE_QA
using System;
using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class RuntimePlaythrough
{
    // Read the counters of a normally completed challenge. The result panel code is
    // shared with the release. A Null run checks all supported aspect classes.
    private bool TryDebrief()
    {
        var args=Environment.GetCommandLineArgs();
        int key=Array.IndexOf(args,"-receipt");
        if(key<0)return false;
        string tag=key+1<args.Length?args[key+1]:string.Empty;
        StartCoroutine(ReviewReceipt(tag));
        return true;
    }

    private IEnumerator ReviewReceipt(string tag)
    {
        if(!Regex.IsMatch(tag,@"\A[a-zA-Z0-9_][a-zA-Z0-9_-]{0,60}\z") || !Application.isBatchMode || !mission.Victory)
        {
            Debug.LogError("RECEIPT_FAIL expected a batch match victory and unique id");
            Application.Quit(32);
            yield break;
        }
        var routine=InspectReceipt(tag);
        for(int frame=0;frame<120;frame++)
        {
            bool more;
            try {more=routine.MoveNext();}
            catch(Exception e){Debug.LogError("RECEIPT_FAIL "+e);Application.Quit(32);yield break;}
            if(!more)
            {
                Debug.Log($"RECEIPT_PASS score={mission.Score} map={MissionSession.MissionId} mode={MissionSession.Mode} timer={mission.Duration:F2} kills={mission.DisabledEnemies} frames={frame}");
                Application.Quit(0);
                yield break;
            }
            yield return routine.Current;
        }
        Debug.LogError("RECEIPT_FAIL did not settle");
        Application.Quit(32);
    }

    private IEnumerator InspectReceipt(string tag)
    {
        var menu=ProductMenuController.Instance;
        menu.VerifyResults();
        bool draw=SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null;
        if(draw)ReviewRenderBudget.Attach(gameObject,true);
        var layout=menu.InspectReceipt();
        while(layout.MoveNext())yield return layout.Current;
        if(!draw)yield break;
        ReviewRenderBudget.Request();
        yield return new WaitForEndOfFrame();
        var image=ReviewRenderBudget.Read(out var signal,out _);
        try
        {
            if(!signal.Useful)throw new InvalidOperationException("Empty result frame");
            var dir=Path.GetFullPath(Path.Combine(Application.dataPath,"..","..","Evidence","Reviews"));
            Directory.CreateDirectory(dir);
            using(var file=new FileStream(Path.Combine(dir,tag+"_"+MissionSession.MissionId+"_result.png"),
                FileMode.CreateNew,FileAccess.Write,FileShare.Read))
            {
                var bytes=image.EncodeToPNG();
                file.Write(bytes,0,bytes.Length);
            }
        }
        finally{Destroy(image);}
    }
}
#endif
