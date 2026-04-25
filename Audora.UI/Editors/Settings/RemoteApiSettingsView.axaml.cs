// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Certificates;
using Audora.UI.Common;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;

namespace Audora.UI.Editors.Settings;

public partial class RemoteApiSettingsView : UserControl
{
    public RemoteApiSettingsView()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
        this.FindControl<Button>("BrowseCertButton")!.Click += OnBrowseCertClicked;
        this.FindControl<Button>("GenerateCertButton")!.Click += OnGenerateCertClicked;
    }

    private async void OnBrowseCertClicked(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var homeFolder = await topLevel.StorageProvider.TryGetFolderFromPathAsync(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Certificate",
            AllowMultiple = false,
            SuggestedStartLocation = homeFolder,
            FileTypeFilter =
            [
                new FilePickerFileType("PFX Certificate") { Patterns = ["*.pfx", "*.p12"] },
                new FilePickerFileType("All Files") { Patterns = ["*"] }
            ]
        });

        if (files.Count > 0 && DataContext is RemoteApiSettingsViewModel vm)
        {
            var pfxPath = files[0].Path.LocalPath;
            vm.RemoteApiCertificatePath = pfxPath;

            var caCertPath = Path.Combine(Path.GetDirectoryName(pfxPath)!, "audora-ca.crt");
            if (File.Exists(caCertPath))
            {
                vm.RemoteApiCaCertificatePath = caCertPath;
            }
        }
    }

    private async void OnGenerateCertClicked(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null || DataContext is not RemoteApiSettingsViewModel vm)
        {
            return;
        }

        var homeFolder = await topLevel.StorageProvider.TryGetFolderFromPathAsync(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select folder for certificates",
            AllowMultiple = false,
            SuggestedStartLocation = homeFolder
        });

        if (folders.Count == 0)
        {
            return;
        }

        var folderPath = folders[0].Path.LocalPath;

        var caExists = File.Exists(Path.Combine(folderPath, "audora-ca.crt"));
        var pfxExists = File.Exists(Path.Combine(folderPath, "audora-server.pfx"));

        if (caExists || pfxExists)
        {
            var message = (caExists, pfxExists) switch
            {
                (true, true) =>
                    "audora-ca.crt and audora-server.pfx already exist in this folder and will be overwritten. Continue?",
                (true, false) => "audora-ca.crt already exists in this folder and will be overwritten. Continue?",
                _ => "audora-server.pfx already exists in this folder and will be overwritten. Continue?"
            };

            var owner = TopLevel.GetTopLevel(this) as Window;
            var dialog = new ConfirmationDialog(message);
            var confirmed = await dialog.ShowDialog<bool?>(owner);
            if (confirmed is not true)
            {
                return;
            }
        }

        try
        {
            var result = CertificateGenerator.Generate(
                folderPath,
                string.IsNullOrWhiteSpace(vm.RemoteApiCertificatePassword) ? null : vm.RemoteApiCertificatePassword);

            vm.RemoteApiCertificatePath = result.ServerPfxPath;
            vm.RemoteApiCaCertificatePath = result.CaCertPath;
            vm.RemoteApiStatus = $"Certificates generated in {folderPath}";
            vm.RemoteApiStatusIsError = false;
        }
        catch (Exception ex)
        {
            vm.RemoteApiStatus = $"Generation failed: {ex.Message}";
            vm.RemoteApiStatusIsError = true;
        }
    }
}