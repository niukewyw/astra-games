#if UNITY_EDITOR || TIDE_QA
using System;

// Every slot maps to at most one presentation. A slow presentation never
// changes the origin, borrows pixels from another frame or alters game time.
internal sealed class CaptureClock
{
    private readonly int rate;
    private int next;
    internal int MissedSlots { get; private set; }
    internal CaptureClock(int fps)
    {
        if (fps <= 0) throw new ArgumentOutOfRangeException(nameof(fps));
        rate = fps;
    }

    internal bool Due(double elapsed)
    {
        // Absorb sub-millisecond present jitter without taking the 120 Hz
        // midpoint frame a full half-slot too early on a 60 Hz target.
        int nearest = checked((int)Math.Floor((elapsed + .0015) * rate));
        if (nearest < next) return false;
        MissedSlots += nearest - next;
        next = nearest + 1;
        return true;
    }

    internal static bool SoundAligned(double first, double duration, double end, double worstDrift)
    {
        // Mixer is asynchronous. Allow startup and a few real mixer buffers at either end.
        return end > 0 && first >= 0 && first <= .12 && duration > 0 &&
            Math.Abs(first + duration - end) <= .12 && worstDrift <= .15;
    }

    internal static bool AtTarget(int frames, double seconds, int fps, double p95)
        => seconds > 0 && frames >= seconds * fps * .98 && p95 <= 1.5 / fps;
}

// Identical locations for the synchronous review grid and the asynchronous
// RGBA8 movie. Exclude alpha, since swapchain alpha can be undefined.
internal struct FrameSignal
{
    private int min, max;
    private ulong signature;
    private int samples;

    internal int Min => min;
    internal int Max => max;
    internal ulong Signature => signature;
    internal bool Useful => samples > 0 && max - min >= 12;
    internal bool Flat => samples == 0 || max == min;
    internal void Add(byte red, byte green, byte blue)
    {
        int value = (red * 54 + green * 183 + blue * 19) >> 8;
        if (samples++ == 0)
        {
            min = max = value;
            signature = 14695981039346656037UL;
        }
        if (min > value) min = value;
        if (max < value) max = value;
        signature = unchecked((signature ^ (uint)value) * 1099511628211UL);
    }

    internal static FrameSignal Measure(byte[] rgba, int width, int height)
    {
        if (width < 1 || height < 1 || rgba == null || rgba.Length != checked(width * height * 4))
            throw new ArgumentException("Unexpected RGBA8 backbuffer dimensions");
        FrameSignal result = default;
        for (int v = 1; v < 36; ++v)
        {
            int row = (v * height / 36) * width;
            for (int u = 1; u < 64; ++u)
            {
                int p = (row + u * width / 64) * 4;
                result.Add(rgba[p], rgba[p + 1], rgba[p + 2]);
            }
        }
        return result;
    }

    public override string ToString() => $"{min}/{max}";
}
#endif
