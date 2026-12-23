// TEMPORARY DIAGNOSTIC: measures where Windows handles go during analyses. Reverted before merge.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Aurena.Tests.Diag;

internal static class HandleDiag
{
    public sealed record Snapshot(int Handles, int Threads, Dictionary<string, int> Types, Dictionary<string, int> ThreadNames, Dictionary<string, int> Keys, Dictionary<string, int> Modules);

    public static Snapshot Take()
    {
        using var p = Process.GetCurrentProcess();
        p.Refresh();
        var names = new Dictionary<string, int>();
        foreach (ProcessThread t in p.Threads)
        {
            var n = OperatingSystem.IsWindows() ? ThreadName(t.Id) : "?";
            if (n is "<unnamed>" or "<err>")
            {
                n += "@" + ModuleOf(p, t);
            }
            names[n] = names.GetValueOrDefault(n) + 1;
        }

        var keys = new Dictionary<string, int>();
        var types = OperatingSystem.IsWindows() ? HandleTypes(p.Id, keys) : new Dictionary<string, int>();
        var modules = new Dictionary<string, int>();
        foreach (ProcessModule m in p.Modules)
        {
            modules[m.ModuleName] = 1;
        }

        return new Snapshot(p.HandleCount, p.Threads.Count, types, names, keys, modules);
    }

    public static string Diff(Snapshot a, Snapshot b)
    {
        var sb = new StringBuilder();
        sb.Append($"handles {a.Handles}->{b.Handles} ({b.Handles - a.Handles:+#;-#;0}), threads {a.Threads}->{b.Threads} ({b.Threads - a.Threads:+#;-#;0})");
        sb.Append(" | types: ").Append(DiffMap(a.Types, b.Types));
        sb.Append(" | threads: ").Append(DiffMap(a.ThreadNames, b.ThreadNames));
        sb.Append(" | modules: ").Append(DiffMap(a.Modules, b.Modules));
        sb.Append(" | keys: ").Append(string.Join(", ", DiffMap(a.Keys, b.Keys).Split(", ").Take(12)));
        return sb.ToString();
    }

    public static string Dump(Snapshot s) =>
        $"handles {s.Handles} threads {s.Threads} | types: {string.Join(", ", s.Types.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key}={kv.Value}"))}"
        + $" | threadnames: {string.Join(", ", s.ThreadNames.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key}={kv.Value}"))}";

    private static string DiffMap(Dictionary<string, int> a, Dictionary<string, int> b) =>
        string.Join(", ", a.Keys.Union(b.Keys)
            .Select(k => (k, d: b.GetValueOrDefault(k) - a.GetValueOrDefault(k)))
            .Where(x => x.d != 0)
            .OrderByDescending(x => Math.Abs(x.d))
            .Select(x => $"{x.k}{x.d:+#;-#}"));

    private static string ThreadName(int id)
    {
        var h = OpenThread(0x0800, false, (uint)id);
        if (h == 0)
        {
            return "<noopen>";
        }

        try
        {
            if (GetThreadDescription(h, out var p) < 0 || p == 0)
            {
                return "<err>";
            }

            var s = Marshal.PtrToStringUni(p) ?? "";
            LocalFree(p);
            return s.Length == 0 ? "<unnamed>" : s;
        }
        finally
        {
            CloseHandle(h);
        }
    }

    private static readonly Dictionary<ushort, string> TypeNames = [];

    private static unsafe Dictionary<string, int> HandleTypes(int pid, Dictionary<string, int> keys)
    {
        var len = 1 << 20;
        nint buf;
        while (true)
        {
            buf = Marshal.AllocHGlobal(len);
            var st = NtQuerySystemInformation(64, buf, len, out var ret);
            if (st == unchecked((int)0xC0000004))
            {
                Marshal.FreeHGlobal(buf);
                len = Math.Max(len * 2, ret + 65536);
                continue;
            }

            if (st < 0)
            {
                Marshal.FreeHGlobal(buf);
                return new Dictionary<string, int> { [$"<status {st:X}>"] = 1 };
            }

            break;
        }

        var result = new Dictionary<string, int>();
        try
        {
            var count = (long)*(nuint*)buf;
            var entry = (byte*)buf + 16;
            for (long i = 0; i < count; i++, entry += 40)
            {
                var owner = (long)*(nuint*)(entry + 8);
                if (owner != pid)
                {
                    continue;
                }

                var value = (nint)(*(nuint*)(entry + 16));
                var typeIndex = *(ushort*)(entry + 30);
                if (!TypeNames.TryGetValue(typeIndex, out var name))
                {
                    name = TypeName(value) ?? $"type{typeIndex}";
                    TypeNames[typeIndex] = name;
                }

                result[name] = result.GetValueOrDefault(name) + 1;
                if (name == "Key")
                {
                    var k = ObjectName(value) ?? "?";
                    keys[k] = keys.GetValueOrDefault(k) + 1;
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }

        return result;
    }

    private static string ModuleOf(Process p, ProcessThread t)
    {
        try
        {
            var a = (long)t.StartAddress;
            foreach (ProcessModule m in p.Modules)
            {
                var b = (long)m.BaseAddress;
                if (a >= b && a < b + m.ModuleMemorySize)
                {
                    return m.ModuleName;
                }
            }

            return $"0x{a:X}";
        }
        catch
        {
            return "?";
        }
    }

    private static unsafe string? ObjectName(nint handle)
    {
        var buf = Marshal.AllocHGlobal(8192);
        try
        {
            if (NtQueryObject(handle, 1, buf, 8192, out _) < 0)
            {
                return null;
            }

            var length = *(ushort*)buf;
            var str = *(nint*)((byte*)buf + 8);
            return str == 0 ? "" : Marshal.PtrToStringUni(str, length / 2);
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }

    private static unsafe string? TypeName(nint handle)
    {
        var buf = Marshal.AllocHGlobal(4096);
        try
        {
            if (NtQueryObject(handle, 2, buf, 4096, out _) < 0)
            {
                return null;
            }

            var length = *(ushort*)buf;
            var str = *(nint*)((byte*)buf + 8);
            return Marshal.PtrToStringUni(str, length / 2);
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }

    [DllImport("ntdll.dll")] private static extern int NtQuerySystemInformation(int cls, nint buf, int len, out int ret);
    [DllImport("ntdll.dll")] private static extern int NtQueryObject(nint h, int cls, nint buf, int len, out int ret);
    [DllImport("kernel32.dll")] private static extern nint OpenThread(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll")] private static extern int GetThreadDescription(nint h, out nint desc);
    [DllImport("kernel32.dll")] private static extern nint LocalFree(nint p);
}
