// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.Security;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Data.Services;

/// <summary>
///     The Windows <see cref="IShareMounter" />. SMB needs no mount point — the UNC path <c>\\host\share</c> is
///     itself the location, so this authenticates it with <c>net use</c> and returns the UNC as the pool's
///     RootPath. NFS (Client for NFS) does need a drive letter, so it maps the export to the first free one.
///     Unmount distinguishes the two by whether the recorded mount point is a UNC path or a drive.
/// </summary>
internal sealed class WindowsShareMounter(ISecretStore secretStore, ILogger<WindowsShareMounter> logger) : IShareMounter
{
    public async Task<MountResult> MountAsync(PoolMountDescriptor descriptor, CancellationToken cancellationToken = default)
    {
        try
        {
            return descriptor.Kind switch
            {
                PoolKind.Smb => await MountSmbAsync(descriptor, cancellationToken),
                PoolKind.Nfs => await MountNfsAsync(descriptor, cancellationToken),
                _ => MountResult.Failed($"Can't mount a {descriptor.Kind} pool on Windows.")
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Mounting {Kind} share {Host}/{Share} failed", descriptor.Kind, descriptor.Host, descriptor.ShareOrExport);
            return MountResult.Failed(ex.Message);
        }
    }

    public async Task UnmountAsync(string mountPoint, CancellationToken cancellationToken = default)
    {
        // A UNC mount point was an SMB connection (net use); a drive letter was an NFS mapping (umount).
        var (file, arguments) = mountPoint.StartsWith(@"\\", StringComparison.Ordinal)
            ? BuildSmbDisconnect(mountPoint)
            : BuildNfsUnmount(mountPoint);

        try
        {
            var (exitCode, _, stderr) = await ProcessExecution.RunAsync(file, arguments, cancellationToken);
            if (exitCode != 0)
            {
                logger.LogWarning("Unmounting {MountPoint} failed: {Error}", mountPoint, stderr.Trim());
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unmounting {MountPoint} threw", mountPoint);
        }
    }

    private async Task<MountResult> MountSmbAsync(PoolMountDescriptor descriptor, CancellationToken cancellationToken)
    {
        var unc = UncPath(descriptor);
        var (file, arguments) = BuildSmbConnect(descriptor, secretStore.Get(PoolSecretKeys.Password(descriptor.PoolId)));
        var (exitCode, _, stderr) = await ProcessExecution.RunAsync(file, arguments, cancellationToken);
        return exitCode == 0
            ? MountResult.Mounted(unc)
            : MountResult.Failed(string.IsNullOrWhiteSpace(stderr) ? $"net use failed (exit {exitCode})" : stderr.Trim());
    }

    private async Task<MountResult> MountNfsAsync(PoolMountDescriptor descriptor, CancellationToken cancellationToken)
    {
        if (FirstFreeDriveLetter() is not { } driveLetter)
        {
            return MountResult.Failed("No free drive letter is available to map the NFS export.");
        }

        var (file, arguments) = BuildNfsMount(descriptor, driveLetter);
        var (exitCode, _, stderr) = await ProcessExecution.RunAsync(file, arguments, cancellationToken);
        return exitCode == 0
            ? MountResult.Mounted($@"{driveLetter}:\")
            : MountResult.Failed(string.IsNullOrWhiteSpace(stderr) ? $"mount failed (exit {exitCode})" : stderr.Trim());
    }

    internal static string UncPath(PoolMountDescriptor descriptor)
        => $@"\\{descriptor.Host}\{descriptor.ShareOrExport}";

    // net use \\host\share [password] /user:username — authenticates the UNC so it's reachable by path. A blank
    // username is a guest connection (no password/user args).
    internal static (string File, IReadOnlyList<string> Arguments) BuildSmbConnect(
        PoolMountDescriptor descriptor, string? password)
    {
        var arguments = new List<string>
        {
            "use",
            UncPath(descriptor)
        };
        if (!string.IsNullOrWhiteSpace(descriptor.Username))
        {
            if (!string.IsNullOrEmpty(password))
            {
                arguments.Add(password);
            }

            arguments.Add($"/user:{descriptor.Username}");
        }

        return ("net", arguments);
    }

    internal static (string File, IReadOnlyList<string> Arguments) BuildSmbDisconnect(string unc)
        => ("net", ["use", unc, "/delete", "/y"]);

    // mount -o anon host:/export X: — Client for NFS maps the export to a drive letter.
    internal static (string File, IReadOnlyList<string> Arguments) BuildNfsMount(
        PoolMountDescriptor descriptor, char driveLetter)
    {
        var export = descriptor.ShareOrExport.StartsWith('/') ? descriptor.ShareOrExport : "/" + descriptor.ShareOrExport;
        return ("mount", ["-o", "anon", $"{descriptor.Host}:{export}", $"{driveLetter}:"]);
    }

    internal static (string File, IReadOnlyList<string> Arguments) BuildNfsUnmount(string mountPoint)
        => ("umount", [mountPoint.TrimEnd('\\')]);

    // The highest free drive letter (Z→F), or null when every letter is taken. Mapping high-down keeps network
    // drives clear of the letters the OS hands to local/removable volumes.
    private static char? FirstFreeDriveLetter()
    {
        var used = DriveInfo.GetDrives()
            .Select(d => char.ToUpperInvariant(d.Name[0]))
            .ToHashSet();

        for (var letter = 'Z'; letter >= 'F'; letter--)
        {
            if (!used.Contains(letter))
            {
                return letter;
            }
        }

        return null;
    }
}