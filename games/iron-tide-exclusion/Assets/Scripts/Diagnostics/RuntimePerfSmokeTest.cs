#if UNITY_EDITOR || TIDE_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

// All large buffers are reserved before warm-up. Sorting, JSON and console output happen after sampling.
[DefaultExecutionOrder(2000)]
public class RuntimePerfSmokeTest : MonoBehaviour
{
    [Flags]
    protected enum Activity { Normal = 0, Shot = 1, Reload = 2, GateRebuild = 4, Waypoint = 8,
        ManagedCollection = 16, ProbeScreenshot = 32, Unfocused = 64, AgentRecovery = 128,
        Equip = 256, Pulse = 512, QaTransition = 1024, Reinforcements = 2048,
        WardenArrived = 4096, WardenLock = 8192, WardenShot = 16384, WardenSpawn = 32768, GuardPathFailure = 65536,
        Purge = 131072, Steam = 262144, TubeBurst = 524288, Hoist = 1048576, Spindle = 2097152, GuardShot = 4194304 }

    [Serializable]
    private sealed class Metric
    {
        public string name;
        public int samples;
        public double mean, p50, p95, p99, max;
    }

    [Serializable]
    private sealed class Hitch
    {
        public int frame;
        public double elapsedSeconds, intervalMs, collectorMs, workloadDriverMs;
        public long mainThreadAllocBytes, managedGrowthBytes, lastGcAllocationBytes, lastDrawCalls, lastTriangles;
        public double latestCpuMainMs, latestRenderMs, latestGpuMs;
        public string observedEvents;
    }

    [Serializable]
    private sealed class Phase
    {
        public string name;
        public int frames, over120Budget, over60Budget, over33ms, over50ms, over100ms, gcCollections, captureIntervals;
        public double seconds, averageFps, minimumObservedFps, low1PercentFps, p99Slack60Ms, p99Slack120Ms;
        public long unityStartBytes, unityPeakBytes, unityEndBytes, managedStartBytes, managedPeakBytes, managedEndBytes;
        public long gcAllocatedInFrameTotal = -1, mainThreadAllocatedTotal = -1;
        public long observedManagedGrowthBytes;
        public Metric intervalMs, excludingMarkedCaptureMs;
        public List<Metric> counters = new List<Metric>();
        public List<string> unavailable = new List<string>();
        public List<Hitch> slowest = new List<Hitch>();
    }

    [Serializable]
    protected sealed class Workload
    {
        public bool protectedPlayer, gateOpen, rebindOk;
        public int reserveAtStart, shots, reloads, guards, mobileGuards, combatGuards, unboundSamples, failedPaths;
        public int patrolGuards, recoveries, stalledEpisodes, partialPathSamples, routeTargets, navBuilds, enemiesRebound;
        public double rebuildMs, playerDistanceM, longestStallSeconds, firingSeconds, pursuitSeconds;
        public float[] guardDistanceM;
        public int[] guardRecoveries;
        public string[] guardNames;
        public DockWorkload dock;
    }

    [Serializable]
    protected sealed class GuardTrace
    {
        public string actor, firstFailureState, firstRecoveryState;
        public int failedPaths, partialPathSamples, recoveries, stalledEpisodes, shots;
        public int yieldPlans, yieldDisplacements;
        public int yieldStopped, yieldRetargeted, yieldExpired, yieldNear, yieldLostPath, yieldReset, yieldRebuilt;
        public bool yieldCarriedIn, yieldPending;
        public double stallObservedAt = -1;
        public string stallState, nearestGuard;
        public Vector3 stallPosition, stallSteeringTarget, stallIntent, nearestPosition;
        public float stallSpeed, nearestDistance = -1;
        public bool stallDetour, nearestBlocked, nearestStopped;
        public double firstFailureSeconds = -1, firstRecoverySeconds = -1, longestStallSeconds;
        public Vector3 firstFailurePosition, firstRecoveryPosition;
        public int investigationFailures, outsideAgentRadius, nearbyFloorSamples;
        public bool firstClueFromRadio, firstClueOnMesh, firstNearbyFloor;
        public double firstCluePulseAge = -1;
        public Vector3 firstClue, firstFloor;
    }

    [Serializable]
    protected sealed class DockWorkload
    {
        public bool poweredFixture, towerLinked, towerSquad, wardenActive;
        public GuardTrace[] navigation;
        public double squadAt, wardenSpawnAt;
        public int controlledTransitions, guardShots, peakAlive, minimumAliveDuringBoss, towerSpawns;
        public int primaryShots, secondaryShots, secondaryReserve, switches, pulses, aimFrames;
        public int bossVolleys, lockedFrames, bossDiversions, bossViewFrames, shotsDuringBoss, bossFrames;
        public double apronDistanceM, towerDistanceM, activeAt, activeSeconds, bossTravelM;
    }

    // The quality label alone can differ from the actual runtime overrides in a mission.
    [Serializable]
    private sealed class Rendering
    {
        public string path, shadows, sunShadow, sunResolution;
        public int defaultPixelLights, pixelLights, probePixels, msaa, cascades;
        public float shadowDistance, lodBias;
    }

    [Serializable]
    private sealed class Report
    {
        public string schema = "tide.performance.v1";
        public string probe, runId, result, startedUtc, buildGuid, gameVersion, scene, mission, platform, unityVersion, os, cpu, gpu, graphicsApi, quality;
        public string firstError, captureFile, captureError;
        public bool nullGraphics, frameTimingEnabled, developmentBuild;
        public int width, height, targetFps, vSync, cpuThreads, ramMB, reportedGraphicsMemoryMB, runtimeErrors;
        public double warmupSeconds, captureRequestedAt, captureElapsedMs;
        public Rendering rendering = new Rendering();
        public Workload workload = new Workload();
        public List<Phase> phases = new List<Phase>();
    }

    private struct Sample
    {
        public int frame, collections;
        public double offset, ms, cpuMs, renderMs, gpuMs, mainMs, presentMs, mainRecorderMs, cpuWindowMs;
        public double collectorMs, workloadDriverMs;
        public long gcAlloc, threadAlloc, drawCalls, triangles, unity, reserved, managed, monoHeap, managedGrowth;
        public Activity events;
    }

    private readonly Report report = new Report();
    private readonly FrameTiming[] timingBuffer = new FrameTiming[1];
    private Sample[] samples;
    private int count, splitIndex, finalIndex, previousCollections, errors;
    private double splitTime;
    private double previousTime, warmupEnd, startedAt, windowAt;
    private long previousAllocation, windowCpuTicks, previousManaged;
    private double previousCollectorMs, previousDriverMs;
    private int windowFirst;
    private ulong lastFrameStamp;
    private bool sampling, finished, captureQueued, supportsThreadAllocation;
    private string firstError, folder;
    private System.Diagnostics.Process process;
    private ProfilerRecorder gcBytes, drawCalls, triangles, mainThread;

    protected virtual bool IsStress => false;
    protected virtual void Prepare() { }
    protected virtual void Drive(double elapsed) { }
    protected virtual void CompleteWindow(double elapsed) { }
    protected virtual bool WorkloadPassed() => true;
    protected Workload Work => report.workload;
    protected Activity PendingEvents { get; set; }
    // Controller and AI updates have already run before LateUpdate. Tag their completed
    // interval now. Work executed after this timestamp belongs to PendingEvents instead.
    protected void MarkObserved(Activity activity)
    {
        if (count > 0) samples[count - 1].events |= activity;
    }
    protected virtual string ProbeName => IsStress ? "stressprobe" : "perfsmoke";
    protected virtual string FirstPhase => "automaticFire";
    protected virtual string SecondPhase => "pursuit";
    protected virtual string FinalPhase => null;
    protected virtual void ReleaseDriver() { }
    protected virtual string WorkloadText => IsStress
        ? $" protectedPlayer={Work.protectedPlayer} shots={Work.shots} reloads={Work.reloads} mobileGuards={Work.mobileGuards} gateOpen={Work.gateOpen} rebindOk={Work.rebindOk} recoveries={Work.recoveries}"
        : "";
    protected void BeginFinalPhase()
    {
        if (splitIndex <= 0 || finalIndex != 0 || count <= splitIndex || FinalPhase == null)
            throw new InvalidOperationException("Unexpected performance phase boundary.");
        finalIndex = count;
    }
    private double Duration => IsStress ? 90.0 : 10.0;

    protected void Awake() => Application.logMessageReceivedThreaded += RecordError;

    protected void Start()
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string key)
            {
                int index = Array.IndexOf(args, key);
                return index >= 0 && index + 1 < args.Length ? args[index + 1] : "";
            }
            report.runId = Arg("-probeRunId");
            if (!System.Text.RegularExpressions.Regex.IsMatch(report.runId, "^[A-Za-z0-9_-]{1,64}$"))
                report.runId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            folder = Path.GetFullPath(Path.Combine(Application.dataPath, Application.isEditor ? ".." : "../..", "Evidence", "Perf"));
            Directory.CreateDirectory(folder);
            report.startedUtc = DateTime.UtcNow.ToString("o");
            report.probe = ProbeName;
            report.buildGuid = Application.buildGUID;
            report.gameVersion = Application.version;
            report.scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            report.mission = MissionSession.MissionId;
            report.platform = Application.platform.ToString();
            report.unityVersion = Application.unityVersion;
            report.developmentBuild = Debug.isDebugBuild;
            report.os = SystemInfo.operatingSystem;
            report.cpu = SystemInfo.processorType;
            report.cpuThreads = SystemInfo.processorCount;
            report.ramMB = SystemInfo.systemMemorySize;
            report.gpu = SystemInfo.graphicsDeviceName;
            report.reportedGraphicsMemoryMB = SystemInfo.graphicsMemorySize;
            report.graphicsApi = SystemInfo.graphicsDeviceType.ToString();
            report.nullGraphics = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
            report.width = Screen.width;
            report.height = Screen.height;
            report.quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
            report.vSync = QualitySettings.vSyncCount;
            report.targetFps = Arg("-probeTargetFps") == "60" ? 60 : 120;
            Application.targetFrameRate = report.targetFps;
            report.warmupSeconds = IsStress ? 2.0 : 1.5;
            report.frameTimingEnabled = FrameTimingManager.IsFeatureEnabled();
            double.TryParse(Arg("-probeCaptureAt"), NumberStyles.Float, CultureInfo.InvariantCulture, out report.captureRequestedAt);
            if (report.captureRequestedAt != 0 && (report.nullGraphics || report.captureRequestedAt < 0 ||
                report.captureRequestedAt > Duration - 1 || double.IsNaN(report.captureRequestedAt)))
                throw new InvalidOperationException("Invalid screenshot time or graphics device.");

            samples = new Sample[(int)((Duration + 3) * 240)];
            gcBytes = Counter(ProfilerCategory.Memory, "GC Allocated In Frame");
            mainThread = Counter(ProfilerCategory.Internal, "Main Thread");
            if (!report.nullGraphics)
            {
                drawCalls = Counter(ProfilerCategory.Render, "Draw Calls Count");
                triangles = Counter(ProfilerCategory.Render, "Triangles Count");
            }
            try { process = System.Diagnostics.Process.GetCurrentProcess(); windowCpuTicks = process.TotalProcessorTime.Ticks; }
            catch (Exception) { process?.Dispose(); process = null; }
            try { supportsThreadAllocation = GC.GetAllocatedBytesForCurrentThread() > 0; }
            catch (NotImplementedException) { supportsThreadAllocation = false; }
            catch (NotSupportedException) { supportsThreadAllocation = false; }
            Prepare();
            var mode = report.rendering;
            mode.defaultPixelLights = QualitySettings.pixelLightCount;
            if (Array.IndexOf(args, "-probePixels") >= 0)
            {
                if (report.nullGraphics || ProbeName != "tidestressprobe" ||
                    Array.IndexOf(args, "-probePixels") != Array.LastIndexOf(args, "-probePixels") ||
                    !int.TryParse(Arg("-probePixels"), NumberStyles.None, CultureInfo.InvariantCulture, out int px) ||
                    px < 1 || px > 8)
                    throw new InvalidOperationException("A single -probePixels 1..8 requires graphical Tide stress.");
                mode.probePixels = px;
                QualitySettings.pixelLightCount = px;
            }
            var camera = PlayerController.Instance ? PlayerController.Instance.PlayerCamera : null;
            mode.path = camera && !report.nullGraphics ? camera.actualRenderingPath.ToString() : "unavailable";
            mode.pixelLights = QualitySettings.pixelLightCount;
            mode.msaa = QualitySettings.antiAliasing;
            mode.cascades = QualitySettings.shadowCascades;
            mode.shadowDistance = QualitySettings.shadowDistance;
            mode.lodBias = QualitySettings.lodBias;
            mode.shadows = QualitySettings.shadows.ToString();
            var sun = RenderSettings.sun;
            mode.sunShadow = sun ? sun.shadows.ToString() : "unavailable";
            mode.sunResolution = sun ? sun.shadowResolution.ToString() : "unavailable";
            Debug.Log(FormattableString.Invariant($"PROBE_RENDER path={mode.path} defaultPixels={mode.defaultPixelLights} override={mode.probePixels} pixels={mode.pixelLights} msaa={mode.msaa} cascades={mode.cascades} distance={mode.shadowDistance:F2} lodBias={mode.lodBias:F2} shadows={mode.shadows} sun={mode.sunShadow} resolution={mode.sunResolution}"));
            warmupEnd = Time.realtimeSinceStartupAsDouble + report.warmupSeconds;
        }
        catch (Exception ex) { Abort(ex); }
    }

    protected void LateUpdate()
    {
        if (finished) return;
        try
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < warmupEnd) return;
            if (!sampling)
            {
                startedAt = previousTime = windowAt = now;
                previousCollections = GC.CollectionCount(0);
                previousAllocation = supportsThreadAllocation ? GC.GetAllocatedBytesForCurrentThread() : 0;
                previousManaged = Profiler.GetMonoUsedSizeLong();
                if (process != null) windowCpuTicks = process.TotalProcessorTime.Ticks;
                sampling = true;
                previousCollectorMs = (Time.realtimeSinceStartupAsDouble - now) * 1000;
                RunWorkload(0);
                return;
            }
            if (count >= samples.Length) throw new InvalidOperationException("Exceeded the preallocated performance sample buffer.");
            double elapsed = now - startedAt;
            Collect(ref samples[count], now, elapsed);
            previousCollectorMs = (Time.realtimeSinceStartupAsDouble - now) * 1000;
            count++;
            previousTime = now;
            PendingEvents = Activity.Normal;
            if (IsStress && splitIndex == 0 && elapsed >= 30.0)
            {
                splitIndex = count;
                splitTime = elapsed;
                if (FinalPhase == null) Work.firingSeconds = elapsed;
            }
            bool complete = IsStress ? splitIndex > 0 && elapsed - splitTime >= 60 : elapsed >= Duration;
            if (complete || errors > 0)
            {
                if (IsStress && splitIndex > 0 && FinalPhase == null) Work.pursuitSeconds = elapsed - splitTime;
                if (complete) CompleteWindow(elapsed);
                Finish(complete);
                return;
            }
            if (!captureQueued && report.captureRequestedAt > 0 && elapsed >= report.captureRequestedAt)
            {
                captureQueued = true;
                StartCoroutine(CaptureOnce());
            }
            RunWorkload(elapsed);
        }
        catch (Exception ex) { Abort(ex); }
    }

    private void RunWorkload(double elapsed)
    {
        if (!IsStress) return;
        double start = Time.realtimeSinceStartupAsDouble;
        Drive(elapsed);
        previousDriverMs = (Time.realtimeSinceStartupAsDouble - start) * 1000;
    }

    private void Collect(ref Sample s, double now, double elapsed)
    {
        s.frame = Time.frameCount;
        s.offset = elapsed;
        s.ms = (now - previousTime) * 1000.0;
        // Costs measured after the preceding LateUpdate timestamp belong to the interval ending here.
        s.collectorMs = previousCollectorMs;
        s.workloadDriverMs = previousDriverMs;
        s.events = PendingEvents;
        if (!Application.isFocused && !report.nullGraphics) s.events |= Activity.Unfocused;
        int collections = GC.CollectionCount(0);
        s.collections = collections - previousCollections;
        if (s.collections > 0) s.events |= Activity.ManagedCollection;
        previousCollections = collections;
        s.unity = Profiler.GetTotalAllocatedMemoryLong();
        s.reserved = Profiler.GetTotalReservedMemoryLong();
        s.managed = Profiler.GetMonoUsedSizeLong();
        // This is an occupancy trend only. Heap granularity and collections prevent exact allocation inference.
        s.managedGrowth = Math.Max(0, s.managed - previousManaged);
        previousManaged = s.managed;
        s.monoHeap = Profiler.GetMonoHeapSizeLong();
        s.gcAlloc = Value(gcBytes);
        s.drawCalls = Value(drawCalls);
        s.triangles = Value(triangles);
        s.mainRecorderMs = Value(mainThread) * 0.000001;
        s.threadAlloc = -1;
        if (supportsThreadAllocation)
        {
            long total = GC.GetAllocatedBytesForCurrentThread();
            if (total >= previousAllocation) s.threadAlloc = total - previousAllocation;
            previousAllocation = total;
        }
        // Aggregate process CPU across all threads over one-second windows. Never treat it as a GPU timer.
        if (process != null && now - windowAt >= 1.0)
        {
            long cpuTicks = process.TotalProcessorTime.Ticks;
            s.cpuWindowMs = (cpuTicks - windowCpuTicks) * 0.0001 / (count + 1 - windowFirst);
            windowAt = now;
            windowCpuTicks = cpuTicks;
            windowFirst = count + 1;
        }
        if (report.nullGraphics || !report.frameTimingEnabled) return;
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, timingBuffer) != 1) return;
        var timing = timingBuffer[0];
        if (timing.frameStartTimestamp <= lastFrameStamp) return;
        lastFrameStamp = timing.frameStartTimestamp;
        s.cpuMs = timing.cpuFrameTime;
        s.mainMs = timing.cpuMainThreadFrameTime;
        s.renderMs = timing.cpuRenderThreadFrameTime;
        s.presentMs = timing.cpuMainThreadPresentWaitTime;
        s.gpuMs = timing.gpuFrameTime;
    }

    private static ProfilerRecorder Counter(ProfilerCategory category, string name)
    {
        try { return ProfilerRecorder.StartNew(category, name, 1); }
        catch (ArgumentException) { return default; }
        catch (InvalidOperationException) { return default; }
    }
    private static long Value(ProfilerRecorder counter) =>
        counter.Valid && counter.IsRunning && counter.Count > 0 ? counter.LastValue : -1;

    private IEnumerator CaptureOnce()
    {
        yield return new WaitForEndOfFrame();
        if (finished) yield break;
        double start = Time.realtimeSinceStartupAsDouble;
        PendingEvents |= Activity.ProbeScreenshot;
        Texture2D image = null;
        try
        {
            image = ScreenCapture.CaptureScreenshotAsTexture();
            if (!image || image.width != Screen.width || image.height != Screen.height)
                throw new InvalidOperationException("Invalid probe screenshot.");
            string filename = report.runId + "-" + ProbeName + ".png";
            using (var file = new FileStream(Path.Combine(folder, filename), FileMode.CreateNew))
            {
                byte[] png = image.EncodeToPNG();
                file.Write(png, 0, png.Length);
            }
            report.captureFile = filename;
        }
        catch (Exception ex) { report.captureError = ex.Message; RecordError(ex.Message, "", LogType.Error); }
        finally
        {
            if (image != null) Destroy(image);
            report.captureElapsedMs = (Time.realtimeSinceStartupAsDouble - start) * 1000.0;
        }
    }

    private Phase Summarize(string label, int from, int to)
    {
        var result = new Phase { name = label, frames = to - from };
        double[] sorted = new double[to - from];
        var indices = new int[to - from];
        for (int i = from; i < to; ++i)
        {
            ref var sample = ref samples[i];
            indices[i - from] = i;
            result.seconds += sample.ms * 0.001;
            if (sample.ms > 1000.0 / 120) result.over120Budget++;
            if (sample.ms > 1000.0 / 60) result.over60Budget++;
            if (sample.ms > 1000.0 / 30) result.over33ms++;
            if (sample.ms > 50) result.over50ms++;
            if (sample.ms > 100) result.over100ms++;
            if ((sample.events & Activity.ProbeScreenshot) != 0) result.captureIntervals++;
            result.gcCollections += sample.collections;
            result.unityPeakBytes = Math.Max(result.unityPeakBytes, sample.unity);
            result.managedPeakBytes = Math.Max(result.managedPeakBytes, sample.managed);
            result.observedManagedGrowthBytes += sample.managedGrowth;
            if (sample.gcAlloc >= 0) result.gcAllocatedInFrameTotal = Math.Max(0, result.gcAllocatedInFrameTotal) + sample.gcAlloc;
            if (sample.threadAlloc >= 0) result.mainThreadAllocatedTotal = Math.Max(0, result.mainThreadAllocatedTotal) + sample.threadAlloc;
        }
        result.unityStartBytes = samples[from].unity;
        result.unityEndBytes = samples[to - 1].unity;
        result.managedStartBytes = samples[from].managed;
        result.managedEndBytes = samples[to - 1].managed;
        result.averageFps = result.frames / result.seconds;

        Metric Stats(string key, Func<Sample, double> get, bool includeZero = false)
        {
            int size = 0;
            double sum = 0;
            for (int i = from; i < to; ++i)
            {
                double value = get(samples[i]);
                if (double.IsInfinity(value) || double.IsNaN(value) || value < 0 || (value == 0 && !includeZero)) continue;
                sorted[size++] = value;
                sum += value;
            }
            if (size == 0) { result.unavailable.Add(key); return null; }
            Array.Sort(sorted, 0, size);
            double Percentile(double q) => sorted[(int)Math.Ceiling(size * q) - 1];
            return new Metric { name = key, samples = size, mean = sum / size, p50 = Percentile(.50),
                p95 = Percentile(.95), p99 = Percentile(.99), max = sorted[size - 1] };
        }
        void CounterStats(string key, Func<Sample, double> get, bool includeZero = false)
        {
            var stats = Stats(key, get, includeZero);
            if (stats != null) result.counters.Add(stats);
        }

        var interval = result.intervalMs = Stats("wallIntervalMs", sample => sample.ms);
        if (interval == null) throw new InvalidOperationException("No positive wall frame intervals.");
        result.minimumObservedFps = 1000.0 / interval.max;
        result.p99Slack60Ms = 1000.0 / 60 - interval.p99;
        result.p99Slack120Ms = 1000.0 / 120 - interval.p99;
        int worstCount = (int)Math.Ceiling(interval.samples * 0.01);
        double slowestMs = 0;
        for (int i = interval.samples - worstCount; i < interval.samples; ++i) slowestMs += sorted[i];
        result.low1PercentFps = 1000.0 * worstCount / slowestMs;
        result.excludingMarkedCaptureMs = Stats("wallWithoutMarkedScreenshotMs",
            s => (s.events & Activity.ProbeScreenshot) != 0 ? -1 : s.ms);

        CounterStats("cpuFrameMs", s => s.cpuMs);
        CounterStats("cpuMainThreadMs", s => s.mainMs);
        CounterStats("cpuRenderThreadMs", s => s.renderMs);
        CounterStats("cpuPresentWaitMs", s => s.cpuMs > 0 ? s.presentMs : -1, true);
        CounterStats("gpuFrameMs", s => s.gpuMs);
        CounterStats("mainThreadRecorderMs", s => s.mainRecorderMs);
        CounterStats("processCpuMsPerFrameInOneSecondWindows", s => s.cpuWindowMs);
        CounterStats("gcAllocatedInFrameBytes", s => s.gcAlloc, true);
        CounterStats("mainThreadAllocatedBytes", s => s.threadAlloc, true);
        CounterStats("observedManagedGrowthBytes", s => s.managedGrowth, true);
        CounterStats("collectorMs", s => s.collectorMs, true);
        if (IsStress) CounterStats("workloadDriverMs", s => s.workloadDriverMs, true);
        CounterStats("unityReservedBytes", s => s.reserved);
        CounterStats("managedHeapBytes", s => s.monoHeap);
        CounterStats("drawCalls", s => s.drawCalls);
        CounterStats("triangles", s => s.triangles);
        Array.Sort(indices, (a, b) => samples[b].ms.CompareTo(samples[a].ms));
        for (int i = 0; i < Math.Min(12, indices.Length); ++i)
        {
            ref var sample = ref samples[indices[i]];
            result.slowest.Add(new Hitch { frame = sample.frame, elapsedSeconds = sample.offset, intervalMs = sample.ms,
                mainThreadAllocBytes = sample.threadAlloc, managedGrowthBytes = sample.managedGrowth,
                lastGcAllocationBytes = sample.gcAlloc, lastDrawCalls = sample.drawCalls, lastTriangles = sample.triangles,
                latestCpuMainMs = sample.mainMs > 0 ? sample.mainMs : -1,
                latestRenderMs = sample.renderMs > 0 ? sample.renderMs : -1,
                latestGpuMs = sample.gpuMs > 0 ? sample.gpuMs : -1,
                collectorMs = sample.collectorMs, workloadDriverMs = sample.workloadDriverMs,
                observedEvents = sample.events.ToString() });
        }
        return result;
    }

    private void RecordError(string message, string trace, LogType type)
    {
        if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert) return;
        Interlocked.Increment(ref errors);
        Interlocked.CompareExchange(ref firstError, message, null);
    }

    private void Finish(bool complete)
    {
        if (report.rendering.pixelLights != QualitySettings.pixelLightCount ||
            (report.rendering.probePixels != 0 && report.rendering.probePixels != report.rendering.pixelLights))
            throw new InvalidOperationException("Pixel light budget changed during the measurement.");
        finished = true;
        Phase all = Summarize("all", 0, count);
        report.phases.Add(all);
        if (IsStress && splitIndex > 0)
        {
            report.phases.Add(Summarize(FirstPhase, 0, splitIndex));
            int boundary = finalIndex > 0 ? finalIndex : count;
            if (boundary > splitIndex) report.phases.Add(Summarize(SecondPhase, splitIndex, boundary));
            if (finalIndex > 0 && finalIndex < count) report.phases.Add(Summarize(FinalPhase, finalIndex, count));
        }
        report.runtimeErrors = errors;
        report.firstError = firstError ?? "";
        bool success = complete && report.runtimeErrors == 0 && all.frames >= 150 && all.averageFps >= 30 &&
            WorkloadPassed() && (report.captureRequestedAt <= 0 || (all.captureIntervals == 1 && !string.IsNullOrEmpty(report.captureFile)));
        report.result = success ? "PASS" : "FAIL";
        string filename = SaveReport();
        string performance = FormattableString.Invariant($"avgFps={all.averageFps:F1} minObservedFps={all.minimumObservedFps:F1} peakMemoryMB={all.unityPeakBytes / 1048576.0:F1} frames={count} p99Ms={all.intervalMs.p99:F3} low1Fps={all.low1PercentFps:F2}");
        string workload = WorkloadText;
        Debug.Log($"{ProbeName.ToUpperInvariant()}_{report.result} {performance} errors={errors} json={filename}{workload}");
        Application.Quit(success ? 0 : IsStress ? 12 : 6);
    }

    private string SaveReport()
    {
        string filename = report.runId + "-" + ProbeName + ".json";
        using (var file = new FileStream(Path.Combine(folder, filename), FileMode.CreateNew))
        using (var writer = new StreamWriter(file)) writer.Write(JsonUtility.ToJson(report, true));
        return filename;
    }

    private void Abort(Exception ex)
    {
        bool canSave = !finished && !string.IsNullOrEmpty(folder) && Directory.Exists(folder);
        finished = true;
        string evidence = "";
        if (canSave)
        {
            report.result = "FAIL";
            report.runtimeErrors = errors + 1;
            report.firstError = firstError ?? ex.Message;
            try
            {
                if (count > 0) report.phases.Add(Summarize("partial", 0, count));
                evidence = " json=" + SaveReport();
            }
            catch (Exception saveError) { evidence = " reportError=" + saveError.Message; }
        }
        Debug.LogError($"{ProbeName.ToUpperInvariant()}_FAIL{evidence} reason={ex}");
        Application.Quit(IsStress ? 12 : 6);
    }

    protected void OnDestroy()
    {
        Application.logMessageReceivedThreaded -= RecordError;
        ReleaseDriver();
        if (report.rendering.probePixels != 0) QualitySettings.pixelLightCount = report.rendering.defaultPixelLights;
        if (gcBytes.Valid) gcBytes.Dispose();
        if (drawCalls.Valid) drawCalls.Dispose();
        if (triangles.Valid) triangles.Dispose();
        if (mainThread.Valid) mainThread.Dispose();
        process?.Dispose();
    }
}
#endif
