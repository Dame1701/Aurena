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
///     The macOS <see cref="IShareMounter" />: SMB via <c>mount_smbfs</c>, NFS via <c>mount -t nfs</c>. Each
///     pool is mounted at its own directory under <see cref="AurenaPaths.MountsDirectory" />. The SMB password
///     is read from the OS secret store just before the mount and passed only inside the mount URL — never
///     stored or logged.
/// </summary>
/// <remarks>
///     The command/URL building is factored into pure static methods so the fiddly part (credential escaping,
///     argument order, the SMB-share-vs-NFS-export distinction) is unit-tested without a real share; only the
///     process execution needs actual hardware, which is exercised opt-in.
/// </remarks>
internal sealed class MacShareMounter(ISecretStore secretStore, ILogger<MacShareMounter> logger) : IShareMounter
{
    public async Task<MountResult> MountAsync(PoolMountDescriptor descriptor, CancellationToken cancellationToken = default)
    {
        var mountPoint = MountPointFor(descriptor.PoolId.ToString());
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
            return MountResult.Failed($"Can't mount a {descriptor.Kind} pool on macOS.");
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
            var (exitCode, _, stderr) = await ProcessExecution.RunAsync("/sbin/umount", [mountPoint], cancellationToken);
            if (exitCode != 0)
            {
                logger.LogWarning("Unmounting {MountPoint} failed: {Error}", mountPoint, stderr.Trim());
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unmounting {MountPoint} threw", mountPoint);
        }

        // Best-effort cleanup of the now-empty mount directory the app created.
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

    internal static string MountPointFor(string poolId)
        => Path.Combine(AurenaPaths.MountsDirectory, poolId);

    // mount_smbfs //[user[:password]@]host/share mountPoint. -N suppresses the interactive password prompt
    // since we supply the credential in the URL.
    internal static (string File, IReadOnlyList<string> Arguments) BuildSmbMount(
        PoolMountDescriptor descriptor, string? password, string mountPoint)
        => ("/sbin/mount_smbfs", ["-N", BuildSmbUrl(descriptor, password), mountPoint]);

    internal static string BuildSmbUrl(PoolMountDescriptor descriptor, string? password)
    {
        var credentials = string.Empty;
        if (!string.IsNullOrEmpty(descriptor.Username))
        {
            // Escape so an '@', ':' or '/' in the username/password can't break the URL structure.
            credentials = Uri.EscapeDataString(descriptor.Username);
            if (!string.IsNullOrEmpty(password))
            {
                credentials += ":" + Uri.EscapeDataString(password);
            }

            credentials += "@";
        }

        return $"//{credentials}{descriptor.Host}/{descriptor.ShareOrExport}";
    }

    // mount -t nfs -o resvport,nolocks host:/export mountPoint. resvport uses a reserved source port (macOS
    // NFS servers commonly require it); nolocks avoids a dependency on the lock daemon.
    internal static (string File, IReadOnlyList<string> Arguments) BuildNfsMount(
        PoolMountDescriptor descriptor, string mountPoint)
    {
        var export = descriptor.ShareOrExport.StartsWith('/') ? descriptor.ShareOrExport : "/" + descriptor.ShareOrExport;
        return ("/sbin/mount", ["-t", "nfs", "-o", "resvport,nolocks", $"{descriptor.Host}:{export}", mountPoint]);
    }
}