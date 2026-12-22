// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.Security;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Data.Services;

/// <summary>
///     The Linux <see cref="IShareMounter" />: SMB via <c>mount -t cifs</c>, NFS via <c>mount -t nfs</c>, each
///     pool mounted at its own directory under <see cref="AurenaPaths.MountsDirectory" />. Structurally the
///     same as the macOS mounter; only the commands differ.
/// </summary>
/// <remarks>
///     <c>mount.cifs</c> / <c>mount -t nfs</c> usually need root (CAP_SYS_ADMIN) or a matching <c>/etc/fstab</c>
///     entry with the <c>user</c> option — on a plain desktop session a mount may fail with EPERM, which
///     surfaces as an <c>Offline</c> pool rather than a crash. A userspace <c>gio mount</c> path could avoid
///     that but can't drop the share at a fixed filesystem path the scanner walks, so the explicit mount is
///     preferred. Credentials go in the mount options; like the macOS URL that's process-argument visible.
/// </remarks>
internal sealed class LinuxShareMounter(ISecretStore secretStore, ILogger<LinuxShareMounter> logger) : IShareMounter
{
    public async Task<MountResult> MountAsync(PoolMountDescriptor descriptor, CancellationToken cancellationToken = default)
    {
        var mountPoint = MacShareMounter.MountPointFor(descriptor.PoolId.ToString());
        try
        {
            Directory.CreateDirectory(mountPoint);
        }
        catch (Exception ex)
        {
            return MountResult.Failed($"Couldn't create the mount point: {ex.Message}");
        }

        var invocation = descriptor.Kind switch
        {
            PoolKind.Smb => BuildSmbMount(descriptor, secretStore.Get(PoolSecretKeys.Password(descriptor.PoolId)), mountPoint),
            PoolKind.Nfs => BuildNfsMount(descriptor, mountPoint),
            _ => (null, null)
        };

        if (invocation is not (string file, { } arguments))
        {
            return MountResult.Failed($"Can't mount a {descriptor.Kind} pool on Linux.");
        }

        try
        {
            var (exitCode, _, stderr) = await ProcessExecution.RunAsync(file, arguments, cancellationToken);
            return exitCode == 0
                ? MountResult.Mounted(mountPoint)
                : MountResult.Failed(string.IsNullOrWhiteSpace(stderr) ? $"mount failed (exit {exitCode})" : stderr.Trim());
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Mounting {Kind} share {Host}/{Share} failed", descriptor.Kind, descriptor.Host, descriptor.ShareOrExport);
            return MountResult.Failed(ex.Message);
        }
    }

    public async Task UnmountAsync(string mountPoint, CancellationToken cancellationToken = default)
    {
        try
        {
            var (exitCode, _, stderr) = await ProcessExecution.RunAsync("/bin/umount", [mountPoint], cancellationToken);
            if (exitCode != 0)
            {
                logger.LogWarning("Unmounting {MountPoint} failed: {Error}", mountPoint, stderr.Trim());
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unmounting {MountPoint} threw", mountPoint);
        }

        try
        {
            if (Directory.Exists(mountPoint) && !Directory.EnumerateFileSystemEntries(mountPoint).Any())
            {
                Directory.Delete(mountPoint);
            }
        }
        catch (IOException)
        {
            // A directory that won't delete (still busy) is harmless — it's reused next mount.
        }
    }

    // mount -t cifs //host/share mountPoint -o <options>.
    internal static (string File, IReadOnlyList<string> Arguments) BuildSmbMount(
        PoolMountDescriptor descriptor, string? password, string mountPoint)
        => ("/bin/mount",
        [
            "-t", "cifs", $"//{descriptor.Host}/{descriptor.ShareOrExport}", mountPoint, "-o",
            BuildCifsOptions(descriptor.Username, password)
        ]);

    // A guest mount when no username is given, otherwise username[,password].
    internal static string BuildCifsOptions(string? username, string? password)
    {
        if (string.IsNullOrEmpty(username))
        {
            return "guest";
        }

        var options = $"username={username}";
        if (!string.IsNullOrEmpty(password))
        {
            options += $",password={password}";
        }

        return options;
    }

    // mount -t nfs host:/export mountPoint.
    internal static (string File, IReadOnlyList<string> Arguments) BuildNfsMount(
        PoolMountDescriptor descriptor, string mountPoint)
    {
        var export = descriptor.ShareOrExport.StartsWith('/') ? descriptor.ShareOrExport : "/" + descriptor.ShareOrExport;
        return ("/bin/mount", ["-t", "nfs", $"{descriptor.Host}:{export}", mountPoint]);
    }
}