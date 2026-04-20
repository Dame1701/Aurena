// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Audora.UI.Certificates;

public static class CertificateGenerator
{
    public static Result Generate(string outputFolder, string? pfxPassword)
    {
        Directory.CreateDirectory(outputFolder);

        var hostname = Dns.GetHostName();
        var localIp = GetLocalIpAddress();

        // CA
        using var caKey = RSA.Create(4096);
        var caReq = new CertificateRequest(
            "CN=Audora Local CA, O=Audora",
            caKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        caReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        caReq.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(caReq.PublicKey, false));

        using var caCert = caReq.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddYears(10));

        var caCertPath = Path.Combine(outputFolder, "audora-ca.crt");
        File.WriteAllBytes(caCertPath, caCert.Export(X509ContentType.Cert));

        // Server cert
        using var serverKey = RSA.Create(2048);
        var serverReq = new CertificateRequest(
            $"CN={hostname}",
            serverKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        serverReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        serverReq.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, false));
        serverReq.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));

        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName($"{hostname}.local");
        san.AddDnsName(hostname);
        san.AddDnsName("localhost");
        san.AddIpAddress(IPAddress.Loopback);
        if (localIp is not null)
        {
            san.AddIpAddress(localIp);
        }

        serverReq.CertificateExtensions.Add(san.Build());

        var serial = new byte[8];
        RandomNumberGenerator.Fill(serial);

        using var serverCertNoKey = serverReq.Create(
            caCert,
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(825),
            serial);

        using var serverCertWithKey = serverCertNoKey.CopyWithPrivateKey(serverKey);

        var pfxPath = Path.Combine(outputFolder, "audora-server.pfx");
        var pfxBytes = string.IsNullOrWhiteSpace(pfxPassword)
            ? serverCertWithKey.Export(X509ContentType.Pfx)
            : serverCertWithKey.Export(X509ContentType.Pfx, pfxPassword);
        File.WriteAllBytes(pfxPath, pfxBytes);

        return new Result(caCertPath, pfxPath);
    }

    private static IPAddress? GetLocalIpAddress()
    {
        return Dns.GetHostEntry(Dns.GetHostName())
            .AddressList
            .FirstOrDefault(ip =>
                ip.AddressFamily == AddressFamily.InterNetwork &&
                !IPAddress.IsLoopback(ip));
    }

    public record Result(string CaCertPath, string ServerPfxPath);
}