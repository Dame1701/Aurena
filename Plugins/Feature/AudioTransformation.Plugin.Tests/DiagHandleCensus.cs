// TEMPORARY DIAGNOSTIC -- reverted after measurement.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AudioTransformation.Plugin.Tests;

internal static class DiagHandleCensus
{
    public static readonly StringBuilder Log = new();
    private static readonly Stopwatch Clock = Stopwatch.StartNew();

    public sealed record Snapshot(int HandleCount, Dictionary<string, int> ByType, Dictionary<int, string> Threads, int PoolThreads, long PoolPending);

    public static Snapshot Take()
    {
        using var p = Process.GetCurrentProcess();
        p.Refresh();
        var threads = new Dictionary<int, string>();
        var modules = new List<(long b, long e, string n)>();
        try
        {
            foreach (ProcessModule m in p.Modules)
            {
                modules.Add(((long)m.BaseAddress, (long)m.BaseAddress + m.ModuleMemorySize, m.ModuleName));
            }
        }
        catch { }

        foreach (ProcessThread t in p.Threads)
        {
            string mod = "?";
            try
            {
                var a = Win32Start(t.Id);
                var m = modules.FirstOrDefault(x => a >= x.b && a < x.e);
                mod = m.n is null ? $"0x{a:x}" : $"{m.n}+0x{a - m.b:x}";
            }
            catch { }

            threads[t.Id] = mod;
        }

        return new Snapshot(p.HandleCount, ByType(), threads, ThreadPool.ThreadCount, ThreadPool.PendingWorkItemCount);
    }

    public static void Note(string label, Snapshot s) =>
        Log.AppendLine($"[{Clock.ElapsedMilliseconds,6} ms] {label}: handles={s.HandleCount} threads={s.Threads.Count} pool={s.PoolThreads} pending={s.PoolPending} types={string.Join(",", s.ByType.OrderBy(k => k.Key).Select(k => $"{k.Key}:{k.Value}"))}");

    public static void Diff(string label, Snapshot a, Snapshot b)
    {
        var types = a.ByType.Keys.Union(b.ByType.Keys)
            .Select(k => (k, d: b.ByType.GetValueOrDefault(k) - a.ByType.GetValueOrDefault(k)))
            .Where(x => x.d != 0).Select(x => $"{x.k}{x.d:+0;-0}");
        var added = b.Threads.Where(t => !a.Threads.ContainsKey(t.Key)).Select(t => $"{t.Key}@{t.Value}");
        var gone = a.Threads.Where(t => !b.Threads.ContainsKey(t.Key)).Select(t => $"{t.Key}@{t.Value}");
        Log.AppendLine($"  DIFF {label}: handles {b.HandleCount - a.HandleCount:+0;-0} types[{string.Join(" ", types)}] threads+[{string.Join(" ", added)}] threads-[{string.Join(" ", gone)}]");
    }

    private static Dictionary<string, int> ByType()
    {
        var result = new Dictionary<string, int>();
        if (!OperatingSystem.IsWindows())
        {
            return result;
        }

        var pid = (long)Environment.ProcessId;
        var size = 1 << 22;
        nint buf;
        while (true)
        {
            buf = Marshal.AllocHGlobal(size);
            var status = NtQuerySystemInformation(64, buf, size, out var needed);
            if (status == 0) break;
            Marshal.FreeHGlobal(buf);
            if ((uint)status != 0xC0000004) return result;
            size = Math.Max(size * 2, needed + 65536);
        }

        try
        {
            var count = Marshal.ReadInt64(buf);
            var names = new Dictionary<int, string>();
            var typeBuf = Marshal.AllocHGlobal(4096);
            for (long i = 0; i < count; i++)
            {
                var e = buf + 16 + (nint)(i * 40);
                if (Marshal.ReadInt64(e, 8) != pid) continue;
                var handle = (nint)Marshal.ReadInt64(e, 16);
                int typeIndex = (ushort)Marshal.ReadInt16(e, 30);
                if (!names.TryGetValue(typeIndex, out var name))
                {
                    name = $"t{typeIndex}";
                    if (NtQueryObject(handle, 2, typeBuf, 4096, out _) == 0)
                    {
                        var len = (ushort)Marshal.ReadInt16(typeBuf);
                        var str = Marshal.ReadIntPtr(typeBuf, 8);
                        if (str != 0) name = Marshal.PtrToStringUni(str, len / 2);
                    }

                    names[typeIndex] = name;
                }

                result[name] = result.GetValueOrDefault(name) + 1;
            }

            Marshal.FreeHGlobal(typeBuf);
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }

        return result;
    }

    private static long Win32Start(int tid)
    {
        var h = OpenThread(0x0040, false, tid);
        if (h == 0) return 0;
        try
        {
            return NtQueryInformationThread(h, 9, out var addr, nint.Size, out _) == 0 ? (long)addr : 0;
        }
        finally
        {
            CloseHandle(h);
        }
    }

    [DllImport("kernel32.dll")]
    private static extern nint OpenThread(int access, bool inherit, int tid);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint h);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationThread(nint h, int cls, out nint value, int len, out int ret);

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int cls, nint buf, int len, out int needed);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryObject(nint handle, int cls, nint buf, int len, out int needed);
}
