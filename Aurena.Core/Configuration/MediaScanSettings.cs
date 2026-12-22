// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;

namespace Aurena.Core.Configuration;

/// <summary>How the media-scan analysis concurrency is chosen.</summary>
public enum MediaScanConcurrencyMode
{
    /// <summary>Gentle — leaves most of the machine free while a sweep runs.</summary>
    Low,

    /// <summary>Balanced default — most cores, a couple left for the UI/OS.</summary>
    Medium,

    /// <summary>Aggressive — nearly every core, fastest sweep, least responsive machine.</summary>
    High,

    /// <summary>A user-entered core count (<see cref="MediaScanSettings.ManualConcurrency" />).</summary>
    Manual
}

// User controls for how hard a media scan pushes the machine — specifically the number of analysis groups
// (albums / retro modules) LoudnessGroupMeasurer measures at once. Synthesis/decoding is CPU-bound and
// embarrassingly parallel across groups, so this is the main throughput lever for a deep-loudness sweep.
// Persisted through SettingsPersistenceService and broadcast as MediaScanSettingsChangedEvent; the running
// value is resolved by MediaScanConcurrency from the current CPU, so a preset scales with the hardware.
public class MediaScanSettings
{
    public const string SectionName = "MediaScan";

    /// <summary>Which concurrency preset (or Manual) is in effect. Balanced by default.</summary>
    public MediaScanConcurrencyMode ConcurrencyMode { get; set; } = MediaScanConcurrencyMode.Medium;

    /// <summary>
    ///     The core count used when <see cref="ConcurrencyMode" /> is <see cref="MediaScanConcurrencyMode.Manual" />.
    ///     Zero means "unset" — the resolver falls back to the balanced preset until the user picks a value.
    /// </summary>
    public int ManualConcurrency { get; set; }
}

/// <summary>
///     Resolves the effective analysis concurrency from a mode + manual value against the current CPU. The
///     presets scale with the machine's <see cref="PhysicalCores">physical</see> core count (not logical, so a
///     hyperthreaded x86 box isn't 2:1 oversubscribed for this FP-bound work — on Apple Silicon, which has no
///     SMT, physical == logical) and stay monotonic (Low ≤ Medium ≤ High). A manual value is clamped to the
///     logical-core <see cref="Ceiling" />, so a power user may still deliberately oversubscribe. Shared by the
///     engine (LoudnessGroupMeasurer) and the settings UI, so both agree on what a preset means.
/// </summary>
public static class MediaScanConcurrency
{

    /// <summary>Lower bound for any resolved value — a sweep always runs at least one group.</summary>
    public const int Floor = 1;

    private const int RelationProcessorCore = 0;
    private const int ErrorInsufficientBuffer = 122;
    // Detected once — physical-core topology doesn't change at runtime, and detection may touch the OS.
    private static readonly Lazy<int> PhysicalCoreCount = new(DetectPhysicalCores);

    // Apple Silicon's performance/efficiency split (0/0 when not a known heterogeneous machine).
    private static readonly Lazy<(int Performance, int Efficiency)> CoreSplitValue = new(DetectCoreSplit);

    /// <summary>
    ///     Physical cores (falling back to logical when detection fails). The presets scale on this so a
    ///     hyperthreaded machine's second SMT thread per core doesn't inflate the count for CPU/FP-bound analysis.
    /// </summary>
    public static int PhysicalCores => PhysicalCoreCount.Value;

    /// <summary>
    ///     Performance ("fast") cores on a heterogeneous CPU — Apple Silicon's P-cores. Zero when the machine has
    ///     no known split (Intel/AMD, older Macs), so callers show the breakdown only when both counts are set.
    /// </summary>
    public static int PerformanceCores => CoreSplitValue.Value.Performance;

    /// <summary>Efficiency ("slow") cores on a heterogeneous CPU — Apple Silicon's E-cores. Zero when unknown.</summary>
    public static int EfficiencyCores => CoreSplitValue.Value.Efficiency;

    /// <summary>Upper bound a manual value is clamped to — every logical processor (a power user may oversubscribe).</summary>
    public static int Ceiling => Math.Max(Floor, Environment.ProcessorCount);

    /// <summary>Gentle: about half the physical cores, leaving the machine fully usable.</summary>
    public static int Low => Math.Max(Floor, (int)Math.Ceiling(PhysicalCores * 0.5));

    /// <summary>Balanced: all but two physical cores, so the UI/OS keep a little headroom.</summary>
    public static int Medium => Math.Max(Low, PhysicalCores - 2);

    /// <summary>Aggressive: all but one physical core — fastest, least responsive.</summary>
    public static int High => Math.Max(Medium, PhysicalCores - 1);

    /// <summary>The core count a preset resolves to (Manual resolves to its clamped/fallback value).</summary>
    public static int Resolve(MediaScanConcurrencyMode mode, int manualConcurrency) => mode switch
    {
        MediaScanConcurrencyMode.Low => Low,
        MediaScanConcurrencyMode.High => High,
        MediaScanConcurrencyMode.Manual => manualConcurrency > 0
            ? Math.Clamp(manualConcurrency, Floor, Ceiling)
            : Medium,
        _ => Medium
    };

    /// <summary>Convenience for the UI: the value a preset would resolve to (Manual shows the balanced value).</summary>
    public static int Resolve(MediaScanSettings settings)
        => Resolve(settings.ConcurrencyMode, settings.ManualConcurrency);

    // Counts real (physical) cores per platform, guarding every OS call and clamping to the logical count. Any
    // failure or an implausible reading falls back to logical processors — the setting must never resolve to
    // zero, and over-counting is safer than crashing on an exotic topology.
    private static int DetectPhysicalCores()
    {
        try
        {
            var detected =
                OperatingSystem.IsMacOS() ? MacPhysicalCores()
                : OperatingSystem.IsLinux() ? LinuxPhysicalCores()
                : OperatingSystem.IsWindows() ? WindowsPhysicalCores()
                : 0;

            return detected > 0 && detected <= Environment.ProcessorCount
                ? detected
                : Environment.ProcessorCount;
        }
        catch
        {
            return Environment.ProcessorCount;
        }
    }

    // macOS: hw.physicalcpu via sysctl (Apple Silicon reports physical == logical — no SMT).
    private static int MacPhysicalCores() => MacSysctlInt("hw.physicalcpu");

    // Apple Silicon exposes its performance/efficiency split as two "perf levels": perflevel0 is the fastest
    // (P-cores), perflevel1 the efficiency (E-cores). Absent on Intel Macs / other platforms → reported as none.
    private static (int Performance, int Efficiency) DetectCoreSplit()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return (0, 0);
        }

        try
        {
            var performance = MacSysctlInt("hw.perflevel0.physicalcpu");
            var efficiency = MacSysctlInt("hw.perflevel1.physicalcpu");
            return performance > 0 && efficiency > 0 ? (performance, efficiency) : (0, 0);
        }
        catch
        {
            return (0, 0);
        }
    }

    // Reads a single integer sysctl by name; returns 0 when the key is absent (call failed).
    private static int MacSysctlInt(string name)
    {
        var value = 0;
        var length = (nuint)sizeof(int);
        return Sysctlbyname(name, ref value, ref length, IntPtr.Zero, 0) == 0 ? value : 0;
    }

    // Linux: count distinct (physical id, core id) pairs in /proc/cpuinfo; siblings on one core collapse to one.
    private static int LinuxPhysicalCores()
    {
        const string path = "/proc/cpuinfo";
        if (!File.Exists(path))
        {
            return 0;
        }

        var cores = new HashSet<(string Package, string Core)>();
        string? packageId = null;
        string? coreId = null;

        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                if (packageId is not null && coreId is not null)
                {
                    cores.Add((packageId, coreId));
                }

                packageId = coreId = null;
                continue;
            }

            var separator = line.IndexOf(':');
            if (separator < 0)
            {
                continue;
            }

            var key = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim();
            if (key == "physical id")
            {
                packageId = value;
            }
            else if (key == "core id")
            {
                coreId = value;
            }
        }

        if (packageId is not null && coreId is not null)
        {
            cores.Add((packageId, coreId));
        }

        return cores.Count;
    }

    // Windows: count RelationProcessorCore entries from GetLogicalProcessorInformation (one per physical core).
    private static int WindowsPhysicalCores()
    {
        uint length = 0;
        if (GetLogicalProcessorInformation(IntPtr.Zero, ref length)
            || Marshal.GetLastWin32Error() != ErrorInsufficientBuffer || length == 0)
        {
            return 0;
        }

        var buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (!GetLogicalProcessorInformation(buffer, ref length))
            {
                return 0;
            }

            var size = Marshal.SizeOf<SystemLogicalProcessorInformation>();
            var count = 0;
            for (var offset = 0; offset + size <= length; offset += size)
            {
                var info = Marshal.PtrToStructure<SystemLogicalProcessorInformation>(buffer + offset);
                if (info.Relationship == RelationProcessorCore)
                {
                    count++;
                }
            }

            return count;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [DllImport("libc", EntryPoint = "sysctlbyname", SetLastError = true)]
    private static extern int Sysctlbyname(
        string name, ref int oldp, ref nuint oldlenp, IntPtr newp, nuint newlen);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLogicalProcessorInformation(IntPtr buffer, ref uint returnLength);

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemLogicalProcessorInformation
    {
        public UIntPtr ProcessorMask;
        public int Relationship;
        public ulong Reserved0;
        public ulong Reserved1;
    }
}