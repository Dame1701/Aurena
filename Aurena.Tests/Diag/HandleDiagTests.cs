// TEMPORARY DIAGNOSTIC. Reverted before merge.
using System.Text;
using Aurena.Audio.GStreamer;
using Aurena.Audio.GStreamer.Native;
using Aurena.Tests.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Diag;

[Collection(nameof(GStreamerPcmBridgeDescriptorLeakTests))]
public sealed class HandleDiagTests
{
    [Fact]
    public void Diag_without_xdgmime()
    {
        _ = new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance);
        var reg = gst_registry_get();
        var feat = gst_registry_lookup_feature(reg, "xdgmime-base");
        var found = feat != 0;
        if (found)
        {
            gst_registry_remove_feature(reg, feat);
            gst_object_unref(feat);
        }

        Run($"xdgmime-base found={found}, removed");
    }

    [System.Runtime.InteropServices.DllImport("gstreamer-1.0-0.dll")] private static extern nint gst_registry_get();
    [System.Runtime.InteropServices.DllImport("gstreamer-1.0-0.dll")] private static extern nint gst_registry_lookup_feature(nint r, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPUTF8Str)] string name);
    [System.Runtime.InteropServices.DllImport("gstreamer-1.0-0.dll")] private static extern void gst_registry_remove_feature(nint r, nint f);
    [System.Runtime.InteropServices.DllImport("gstreamer-1.0-0.dll")] private static extern void gst_object_unref(nint o);

    [Fact]
    public void Diag_handles_per_analysis() => Run("baseline");

    private static void Run(string label)
    {
        var sb = new StringBuilder($"\nDIAG-BEGIN {label}\n");
        var s0 = HandleDiag.Take();
        sb.AppendLine("start: " + HandleDiag.Dump(s0));
        GStreamerRuntime runtime;
        try
        {
            runtime = new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance);
        }
        catch (Exception ex)
        {
            return;
        }

        if (!GstElement.IsAvailable("rganalysis"))
        {
            return;
        }

        Thread.Sleep(500);
        var s1 = HandleDiag.Take();
        sb.AppendLine("runtime: " + HandleDiag.Diff(s0, s1));
        var r2 = new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance);
        Thread.Sleep(500);
        var s2 = HandleDiag.Take();
        sb.AppendLine("second runtime: " + HandleDiag.Diff(s1, s2));

        var analyser = new GStreamerLoudnessAnalyser(runtime, NullLogger<GStreamerLoudnessAnalyser>.Instance);
        var path = Path.Combine(Path.GetTempPath(), $"aurena_diag_{Guid.NewGuid():N}.wav");
        File.Copy(WavPath(), path);
        var prev = s2;
        for (var i = 0; i < 23; i++)
        {
            analyser.AnalyseFileAsync(path, CancellationToken.None).GetAwaiter().GetResult();
            var s = HandleDiag.Take();
            sb.AppendLine($"analysis {i}: " + HandleDiag.Diff(prev, s));
            prev = s;
        }

        var afterAll = prev;
        for (var t = 1; t <= 10; t++)
        {
            Thread.Sleep(1000);
            var s = HandleDiag.Take();
            sb.AppendLine($"idle {t}s: " + HandleDiag.Diff(prev, s));
            prev = s;
        }

        sb.AppendLine("idle total: " + HandleDiag.Diff(afterAll, prev));
        sb.AppendLine("end: " + HandleDiag.Dump(prev));
        sb.AppendLine("start->end: " + HandleDiag.Diff(s0, prev));
        File.Delete(path);
        GC.KeepAlive(r2);
        Assert.Fail(sb.Append("DIAG-END").ToString());
    }

    private static string WavPath()
    {
        var path = Path.Combine(Path.GetTempPath(), "aurena_diag_src.wav");
        const int rate = 44100;
        var frames = rate / 5;
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8.ToArray()); w.Write(36 + frames * 4); w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(rate);
        w.Write(rate * 4); w.Write((short)4); w.Write((short)16);
        w.Write("data"u8.ToArray()); w.Write(frames * 4);
        for (var i = 0; i < frames; i++)
        {
            var v = (short)(Math.Sin(2 * Math.PI * 440 * i / rate) * 16000);
            w.Write(v); w.Write(v);
        }

        return path;
    }
}
