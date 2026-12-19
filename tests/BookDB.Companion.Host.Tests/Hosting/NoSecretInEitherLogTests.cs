using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using BookDB.Contracts;
using BookDB.Mobile.Connection;
using BookDB.Mobile.Diagnostics;
using BookDB.Mobile.Identity;
using BookDB.Mobile.Pairing;
using BookDB.Mobile.Staging;
using BookDB.Mobile.Upload;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Companion.Host.Tests.Hosting;

/// <summary>
/// A log a user attaches to a report goes wherever they send it, so neither end may write what would let
/// someone else pair as this phone, impersonate the computer, or read the books. With diagnostics on at both
/// ends, a pairing, a reconnect through discovery and an upload run over loopback, and both logs are searched
/// for the pairing code, its parts, both certificates' thumbprints, the device's private key and a photo.
/// </summary>
public sealed class NoSecretInEitherLogTests : IDisposable
{
    private readonly string _phoneData = Path.Combine(TestTemp.Root, $"bookdb_no_secret_{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_phoneData))
            Directory.Delete(_phoneData, recursive: true);
    }

    [Fact]
    public async Task APairingAReconnectAndAnUpload_LeaveNoSecretInEitherLog()
    {
        var desktopLog = new RecordingLoggerProvider();
        await using var harness = new CompanionHostHarness(diagnostics: desktopLog);
        await harness.StartWithDiscoveryAsync();
        int port = harness.Host.BoundPort;

        string phoneLog;
        PairingPayload payload = harness.CreatePayload();
        byte[] photo = MobileUploadFlowTests.Jpeg(0x7f);
        using (var diagnostics = new CompanionDiagnostics(_phoneData, "test") { Enabled = true })
        {
            var store = new FileIdentityStore(_phoneData);
            var channelFactory = new CompanionChannelFactory();
            var coordinator = new PairingCoordinator(channelFactory, store, diagnostics.Logger);
            Assert.Equal(
                PairingOutcome.Paired,
                await coordinator.PairAsync(payload.ToQrString(), "Kitchen tablet", TestContext.Current.CancellationToken));

            // The address on file goes stale, so the reconnect has to go through discovery as well.
            store.Save(store.Load()! with { Endpoint = $"127.0.0.2:{port}" });
            var locator = new UdpDesktopLocator([IPAddress.Loopback], TimeSpan.FromSeconds(3), diagnostics.Logger);
            using var connection = new ConnectionService(store, channelFactory, locator, diagnostics.Logger);

            var staging = new FileStagingStore(_phoneData);
            staging.Save(new StagedBook
            {
                ClientItemId = "aaa1",
                Isbn = "9780306406157",
                Images = [new StagedImage { Type = ScanImageType.FrontCover, Jpeg = photo }],
            });
            var result = await new UploadService(staging, connection)
                .RunAsync(_ => { }, TestContext.Current.CancellationToken);

            Assert.Equal(UploadResult.Completed, result);
            Assert.Single(harness.Intake.Taken);
            diagnostics.Enabled = false;
            phoneLog = string.Concat(diagnostics.LogFiles.Select(File.ReadAllText));
        }

        var desktop = string.Join(
            Environment.NewLine,
            desktopLog.Entries.Select(entry => entry.Message + Environment.NewLine + entry.Exception));

        // Both logs saw the run, or finding nothing in them would prove nothing.
        Assert.Contains("Pairing: Paired", phoneLog);
        Assert.Contains("paired computer true", phoneLog);
        Assert.Contains("opened from", desktop);
        Assert.Contains("probe True, this instance True", desktop);

        foreach (var (what, secret) in Secrets(payload, photo))
        {
            Assert.False(phoneLog.Contains(secret, StringComparison.OrdinalIgnoreCase), $"The phone's log carries {what}.");
            Assert.False(desktop.Contains(secret, StringComparison.OrdinalIgnoreCase), $"The desktop's log carries {what}.");
        }
    }

    /// <summary>Each secret whole, and a slice from its middle, since a line could carry part of one.</summary>
    private static IEnumerable<(string What, string Secret)> Secrets(PairingPayload payload, byte[] photo)
    {
        using var client = X509CertificateLoader.LoadPkcs12(
            Convert.FromBase64String(payload.ClientPfxBase64), null, X509KeyStorageFlags.Exportable);
        AsymmetricAlgorithm key = (AsymmetricAlgorithm?)client.GetECDsaPrivateKey() ?? client.GetRSAPrivateKey()!;
        using (key)
        {
            var whole = new List<(string, string)>
            {
                ("the pairing code", payload.ToQrString()),
                ("the device's certificate and key as the code carries them", payload.ClientPfxBase64),
                ("the device's private key", Convert.ToBase64String(key.ExportPkcs8PrivateKey())),
                ("the device certificate's SHA-1 thumbprint", client.Thumbprint),
                ("the device certificate's SHA-256 thumbprint", client.GetCertHashString(HashAlgorithmName.SHA256)),
                ("a photo", Convert.ToBase64String(photo)),
            };
            whole.AddRange(payload.ServerThumbprints.Select(thumbprint => ("a pinned server thumbprint", thumbprint)));

            foreach (var (what, secret) in whole)
            {
                yield return (what, secret);
                yield return ($"part of {what}", secret.Substring(secret.Length / 2 - 12, 24));
            }
        }
    }
}
