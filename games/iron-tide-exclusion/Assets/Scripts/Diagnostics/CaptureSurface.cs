#if UNITY_EDITOR || TIDE_QA
using System;
using UnityEngine;
using UnityEngine.Rendering;

// Call only at end-of-frame in a graphical player. Never re-render a camera:
// that would drop overlays, change lens effects and hide presentation faults.
internal static class CaptureSurface
{
    internal static bool CanRead => Screen.width > 0 && Screen.height > 0 &&
        (Application.isEditor || SplashScreen.isFinished) && Camera.allCamerasCount > 0;

    internal static string Context => $"frame={Time.frameCount} presented={Time.renderedFrameCount} " +
        $"focused={Application.isFocused} background={Application.runInBackground} batch={Application.isBatchMode} " +
        $"splashDone={SplashScreen.isFinished} size={Screen.width}x{Screen.height} cameras={Camera.allCamerasCount} " +
        $"activeRT={(RenderTexture.active ? RenderTexture.active.name : "none")}";

    private static FrameSignal ReadGrid(Texture2D image)
    {
        FrameSignal signal = default;
        if (!image || image.width != Screen.width || image.height != Screen.height) return signal;
        for (int v = 1; v < 36; ++v)
        for (int u = 1; u < 64; ++u)
        {
            Color32 pixel = image.GetPixel(u * image.width / 64, v * image.height / 36);
            signal.Add(pixel.r, pixel.g, pixel.b);
        }
        return signal;
    }

    internal static Texture2D Read(out FrameSignal signal, out string method)
    {
        var previous = RenderTexture.active;
        Texture2D pixels = null;
        try
        {
            RenderTexture.active = null;
            method = "screenshot";
            pixels = ScreenCapture.CaptureScreenshotAsTexture();
            signal = ReadGrid(pixels);
            if (signal.Useful) return pixels;

            // Same game frame and no time advance. This disambiguates an invalid
            // ScreenCapture transfer from an empty swap chain on a hidden window.
            if (pixels) UnityEngine.Object.Destroy(pixels);
            method = $"readpixels_after_{signal}";
            RenderTexture.active = null;
            pixels = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0, false);
            pixels.Apply(false, false);
            signal = ReadGrid(pixels);
            return pixels;
        }
        catch
        {
            if (pixels) UnityEngine.Object.Destroy(pixels);
            throw;
        }
        finally { RenderTexture.active = previous; }
    }

    // Startup only. A valid first frame is required before fixture actions, so
    // a frozen splash cannot consume the entire shot list or the title sequence.
    internal static bool Check(out string detail)
    {
        if (!CanRead) { detail = "no_present"; return false; }
        Texture2D pixels = null;
        try
        {
            pixels = Read(out var signal, out var method);
            detail = $"source={method} range={signal}";
            return signal.Useful;
        }
        catch (Exception ex)
        {
            detail = ex.GetType().Name + " " + ex.Message;
            return false;
        }
        finally { if (pixels) UnityEngine.Object.Destroy(pixels); }
    }
}
#endif
