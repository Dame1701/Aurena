// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.Security;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;

namespace Aurena.UI.Editors;

/// <summary>
///     Settings body for an SMB/CIFS pool: host, share, and optional credentials (a blank username is a guest
///     mount). The password uses the reveal-toggle pattern shared with the other secret fields; it's held in
///     memory only until Save (or Test) writes it to the OS secret store.
/// </summary>
public sealed class SmbPoolSettingsViewModel(IShareMounter shareMounter, ISecretStore secretStore)
    : NetworkPoolSettingsViewModel(shareMounter, secretStore)
{
    public override PoolKind Kind => PoolKind.Smb;

    public string Username
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string Password
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool IsPasswordVisible
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(PasswordChar));
            this.RaisePropertyChanged(nameof(PasswordToggleIconKind));
        }
    }

    public char PasswordChar => IsPasswordVisible ? '\0' : '•';

    public IconDescriptor PasswordToggleIconKind =>
        IsPasswordVisible ? PackIconPhosphorIconsKind.EyeSlash : PackIconPhosphorIconsKind.Eye;

    public ReactiveCommand<Unit, Unit> TogglePasswordVisibilityCommand
        => field ??= ReactiveCommand.Create(() => { IsPasswordVisible = !IsPasswordVisible; });

    protected override string? PasswordForMount => string.IsNullOrEmpty(Password) ? null : Password;

    protected override string? UsernameForDescriptor => string.IsNullOrWhiteSpace(Username) ? null : Username;
}