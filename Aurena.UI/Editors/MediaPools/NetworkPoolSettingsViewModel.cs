// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Security;
using Aurena.Core.TypedIds;
using Aurena.UI.Common;
using ReactiveUI;
using Serilog;

namespace Aurena.UI.Editors;

/// <summary>
///     Shared body for a network pool (SMB/NFS): a host and a share/export, plus the Test-connection action.
///     The pool it edits is identified by <see cref="PoolId" /> (set by the editor) so the descriptor and the
///     secret-store key can be built without the child VM reaching back into the editor. The concrete SMB
///     subclass adds credentials.
/// </summary>
public abstract class NetworkPoolSettingsViewModel : PoolTypeSettingsViewModel
{
    private readonly ObservableAsPropertyHelper<bool> _isComplete;
    private readonly ISecretStore _secretStore;
    private readonly IShareMounter _shareMounter;

    protected NetworkPoolSettingsViewModel(IShareMounter shareMounter, ISecretStore secretStore)
    {
        _shareMounter = shareMounter;
        _secretStore = secretStore;

        _isComplete = this.WhenAnyValue(
                x => x.Host,
                x => x.ShareOrExport,
                (host, share) => !string.IsNullOrWhiteSpace(host) && !string.IsNullOrWhiteSpace(share))
            .ToProperty(this, x => x.IsComplete);

        TestConnectionCommand = ReactiveCommand.CreateFromTask(
            TestConnectionAsync, this.WhenAnyValue(x => x.IsComplete));
    }

    // The pool being edited — supplied by the editor so a mount descriptor and the pool's secret key can be
    // derived. MediaPoolId.Empty until a pool is selected.
    public MediaPoolId PoolId { get; set; }

    public string Host
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // The SMB share name or the NFS export path. Labelled per-kind in the view.
    public string ShareOrExport
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // Whether the required fields are filled in — gates both Save (via the editor) and Test-connection.
    public bool IsComplete => _isComplete.Value;

    public string TestStatus
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool TestStatusIsError
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> TestConnectionCommand { get; }

    // The credential to use for a mount, or null for none — overridden by the SMB subclass.
    protected virtual string? PasswordForMount => null;

    // The username to put in the descriptor, or null — overridden by the SMB subclass.
    protected virtual string? UsernameForDescriptor => null;

    private async Task TestConnectionAsync()
    {
        TestStatus = "Connecting…";
        TestStatusIsError = false;

        // The mounter reads the password from the secret store under the pool's key, so stash the typed one
        // there first — the same place Save persists it, so a successful test leaves the credential ready.
        if (PoolId != MediaPoolId.Empty && PasswordForMount is { } password)
        {
            _secretStore.Set(PoolSecretKeys.Password(PoolId), password);
        }

        var descriptor = new PoolMountDescriptor(
            PoolId, Kind, Host.Trim(), ShareOrExport.Trim(), UsernameForDescriptor);

        try
        {
            var result = await _shareMounter.MountAsync(descriptor);
            if (result is { Success: true, MountPoint: { } mountPoint })
            {
                // Prove it and leave nothing mounted — Test is a check, not an activation.
                await _shareMounter.UnmountAsync(mountPoint);
                TestStatus = "Connected successfully.";
                TestStatusIsError = false;
            }
            else
            {
                TestStatus = result.Error ?? "Couldn't connect.";
                TestStatusIsError = true;
            }
        }
        catch (Exception ex)
        {
            TestStatus = FriendlyError.Describe(ex);
            Log.Logger.Error(ex, "Testing the connection to {Host} failed", Host);
            TestStatusIsError = true;
        }
    }
}