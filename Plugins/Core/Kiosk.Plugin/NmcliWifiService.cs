// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Kiosk.Plugin;

// Drives Wi-Fi through NetworkManager's CLI. Arguments are passed via ArgumentList (never a shell
// string) so SSIDs and passwords with spaces or special characters can't break or inject commands.
internal sealed class NmcliWifiService(ILogger<NmcliWifiService> logger) : IWifiService
{
    public async Task<bool> IsSupportedAsync(CancellationToken cancellationToken = default)
    {
        var (exitCode, stdout, _) = await RunAsync(cancellationToken, "-t", "-f", "TYPE", "device", "status");
        return exitCode == 0 && stdout.Split('\n').Any(line => line.Trim() == "wifi");
    }

    public async Task<IReadOnlyList<WifiNetwork>> ScanAsync(CancellationToken cancellationToken = default)
    {
        // The radio is off when the appliance is on ethernet; turn it on before listing.
        await RunAsync(cancellationToken, "radio", "wifi", "on");

        var saved = await GetSavedSsidsAsync(cancellationToken);

        var (exitCode, stdout, stderr) = await RunAsync(
            cancellationToken, "-t", "-f", "IN-USE,SSID,SIGNAL,SECURITY", "device", "wifi", "list", "--rescan", "auto");
        if (exitCode != 0)
        {
            logger.LogWarning("nmcli wifi list failed: {Error}", stderr);
            return [];
        }

        var byStrongest = new Dictionary<string, WifiNetwork>(StringComparer.Ordinal);
        foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = SplitTerse(line);
            if (fields.Count < 4 || string.IsNullOrEmpty(fields[1]))
            {
                continue;
            }

            var ssid = fields[1];
            var isActive = fields[0] == "*";
            _ = int.TryParse(fields[2], out var signal);
            var secured = fields[3] is not ("" or "--");

            var network = new WifiNetwork(ssid, signal, secured, isActive, saved.Contains(ssid));
            if (!byStrongest.TryGetValue(ssid, out var existing) || network.Signal > existing.Signal || isActive)
            {
                byStrongest[ssid] = existing is null
                    ? network
                    : network with
                    {
                        IsActive = existing.IsActive || isActive
                    };
            }
        }

        return byStrongest.Values
            .OrderByDescending(n => n.IsActive)
            .ThenByDescending(n => n.Signal)
            .ToList();
    }

    public async Task<WifiActionResult> ConnectAsync(string ssid, string? password, bool hidden,
        CancellationToken cancellationToken = default)
    {
        var args = new List<string>
        {
            "device",
            "wifi",
            "connect",
            ssid
        };
        if (!string.IsNullOrEmpty(password))
        {
            args.Add("password");
            args.Add(password);
        }

        if (hidden)
        {
            args.Add("hidden");
            args.Add("yes");
        }

        var (exitCode, _, stderr) = await RunAsync(cancellationToken, args.ToArray());
        return exitCode == 0
            ? new WifiActionResult(true, null)
            : new WifiActionResult(false, CleanError(stderr));
    }

    public async Task<WifiActionResult> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        var device = await GetWifiDeviceAsync(cancellationToken);
        if (device is null)
        {
            return new WifiActionResult(false, "No Wi-Fi device found.");
        }

        var (exitCode, _, stderr) = await RunAsync(cancellationToken, "device", "disconnect", device);
        return exitCode == 0
            ? new WifiActionResult(true, null)
            : new WifiActionResult(false, CleanError(stderr));
    }

    public async Task<WifiActionResult> ForgetAsync(string ssid, CancellationToken cancellationToken = default)
    {
        var (exitCode, _, stderr) = await RunAsync(cancellationToken, "connection", "delete", "id", ssid);
        return exitCode == 0
            ? new WifiActionResult(true, null)
            : new WifiActionResult(false, CleanError(stderr));
    }

    private async Task<IReadOnlySet<string>> GetSavedSsidsAsync(CancellationToken cancellationToken)
    {
        var (exitCode, stdout, _) = await RunAsync(cancellationToken, "-t", "-f", "NAME,TYPE", "connection", "show");
        if (exitCode != 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var saved = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = SplitTerse(line);
            if (fields.Count >= 2 && fields[1].Contains("wireless", StringComparison.Ordinal))
            {
                saved.Add(fields[0]);
            }
        }

        return saved;
    }

    private async Task<string?> GetWifiDeviceAsync(CancellationToken cancellationToken)
    {
        var (exitCode, stdout, _) = await RunAsync(cancellationToken, "-t", "-f", "DEVICE,TYPE", "device", "status");
        if (exitCode != 0)
        {
            return null;
        }

        foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = SplitTerse(line);
            if (fields.Count >= 2 && fields[1] == "wifi")
            {
                return fields[0];
            }
        }

        return null;
    }

    // nmcli terse output separates fields with ':' and escapes literal ':' and '\' inside a field as
    // '\:' and '\\' — split on unescaped colons and unescape the rest.
    private static List<string> SplitTerse(string line)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '\\' && i + 1 < line.Length)
            {
                field.Append(line[++i]);
            }
            else if (c == ':')
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else
            {
                field.Append(c);
            }
        }

        fields.Add(field.ToString());
        return fields;
    }

    private static string CleanError(string stderr)
    {
        if (string.IsNullOrWhiteSpace(stderr))
        {
            return "Connection failed.";
        }

        var message = stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.Trim() ?? stderr;
        return message.StartsWith("Error: ", StringComparison.Ordinal) ? message["Error: ".Length..] : message;
    }

    private async Task<(int ExitCode, string StdOut, string StdErr)> RunAsync(CancellationToken cancellationToken,
        params string[] args)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo("nmcli")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            }
        };

        foreach (var arg in args)
        {
            process.StartInfo.ArgumentList.Add(arg);
        }

        try
        {
            process.Start();
            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            return (process.ExitCode, (await stdoutTask).Trim(), (await stderrTask).Trim());
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "nmcli {Args} failed", string.Join(' ', args));
            return (-1, string.Empty, ex.Message);
        }
    }
}