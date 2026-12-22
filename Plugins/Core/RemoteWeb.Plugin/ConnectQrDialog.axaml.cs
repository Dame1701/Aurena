// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using QRCoder;

namespace RemoteWeb.Plugin;

// A small centred dialog that shows a QR code for the remote web URL plus the URL as text.
// The QR encodes the raw IPv4 address (not the `.local` mDNS name) because phones — Android in
// particular — can't resolve `.local`, but can always reach the IP. Scanning it opens the web UI.
internal partial class ConnectQrDialog : WindowDialog
{
    public ConnectQrDialog() : this("http://localhost")
    {
    }

    public ConnectQrDialog(string url)
    {
        InitializeComponent();
        UrlText.Text = url;
        QrImage.Source = GenerateQrBitmap(url);
    }

    private void CloseButton_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private static Bitmap GenerateQrBitmap(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data);
        // 10 px/module gives a crisp code that the 240px Image renders nearest-neighbour (no blur).
        using var stream = new MemoryStream(png.GetGraphic(10));
        return new Bitmap(stream);
    }
}