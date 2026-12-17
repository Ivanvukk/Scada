using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>One request the stub received.</summary>
internal sealed record StubRequest(DateTimeOffset At, string Method, string Path);

/// <summary>
/// Stand-in for ManagementService: a Kestrel HTTPS server in the test process that serves the configuration document of
/// one device on <c>GET /api/devices/{deviceId}/configuration</c> (ADR-0002 section 5), and records every request.
/// </summary>
/// <remarks>
/// Its certificate is self-signed for 127.0.0.1 and added to the user's .NET trust store (<c>CurrentUser\Root</c>) while the
/// stub runs, so the service's default HTTPS validation trusts it as it trusts ManagementService in production. Dispose removes it.
/// </remarks>
internal sealed class ManagementServiceStub : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly X509Certificate2 _trusted;
    private readonly X509Certificate2 _serverCertificate;
    private readonly TempDirectory _root;
    private readonly ConcurrentQueue<StubRequest> _requests;

    private ManagementServiceStub(WebApplication app, X509Certificate2 trusted, X509Certificate2 serverCertificate, TempDirectory root,
        ConcurrentQueue<StubRequest> requests)
    {
        _app = app;
        _trusted = trusted;
        _serverCertificate = serverCertificate;
        _root = root;
        _requests = requests;
    }

    /// <summary>Https base URL of the stub, for <c>ManagementService:BaseUrl</c>.</summary>
    public Uri BaseUrl { get; private set; } = null!;

    /// <summary>Every request so far, in arrival order.</summary>
    public IReadOnlyList<StubRequest> Requests => _requests.ToArray();

    /// <summary>Path of the configuration endpoint of a device.</summary>
    public static string ConfigurationPath(Guid deviceId) => $"/api/devices/{deviceId:D}/configuration";

    /// <summary>Starts the stub on a free loopback port.</summary>
    /// <param name="device">Device whose configuration the stub serves. Other paths return 404.</param>
    /// <param name="responseDelay">Wait before the answer, to make the service's request time out. None by default.</param>
    public static async Task<ManagementServiceStub> StartAsync(TestDeviceConfiguration device, TimeSpan responseDelay = default)
    {
        var serverCertificate = CreateCertificate();
        var trusted = X509CertificateLoader.LoadCertificate(serverCertificate.RawData);
        var root = new TempDirectory();
        var requests = new ConcurrentQueue<StubRequest>();
        var document = device.ManagementServiceDocument();
        var path = ConfigurationPath(device.DeviceId);

        // The content root is an empty folder, so no appsettings file of the build output is loaded.
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = [],
            EnvironmentName = Environments.Production,
            ContentRootPath = root.Path
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(serverCertificate)));
        var app = builder.Build();
        app.Run(async context =>
        {
            requests.Enqueue(new StubRequest(DateTimeOffset.UtcNow, context.Request.Method, context.Request.Path.Value ?? string.Empty));
            try
            {
                if (responseDelay > TimeSpan.Zero)
                {
                    await Task.Delay(responseDelay, context.RequestAborted);
                }

                if (HttpMethods.IsGet(context.Request.Method) && context.Request.Path.Equals(path, StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync(document, context.RequestAborted);
                    return;
                }

                context.Response.StatusCode = StatusCodes.Status404NotFound;
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
            {
                // The client gave up, for example on its request timeout.
            }
        });

        var stub = new ManagementServiceStub(app, trusted, serverCertificate, root, requests);
        try
        {
            Trust(trusted, add: true);
            await app.StartAsync();
            var address = new Uri(app.Urls.First());
            stub.BaseUrl = new Uri($"https://127.0.0.1:{address.Port}/");
        }
        catch
        {
            await stub.DisposeAsync();
            throw;
        }

        return stub;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await _app.StopAsync(stop.Token);
            await _app.DisposeAsync();
        }
        finally
        {
            Trust(_trusted, add: false);
            _trusted.Dispose();
            _serverCertificate.Dispose();
            _root.Dispose();
        }
    }

    /// <summary>Adds the certificate to, or removes it from, the user's .NET trust store.</summary>
    private static void Trust(X509Certificate2 certificate, bool add)
    {
        using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadWrite);
        if (add)
        {
            store.Add(certificate);
        }
        else
        {
            store.Remove(certificate);
        }
    }

    /// <summary>Creates a self-signed TLS server certificate for 127.0.0.1 and localhost, valid for one day.</summary>
    private static X509Certificate2 CreateCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=scada-it-management-stub", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        names.AddDnsName("localhost");
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        var now = DateTimeOffset.UtcNow;
        using var created = request.CreateSelfSigned(now.AddMinutes(-5), now.AddDays(1));
        // Reloaded from PFX, so the TLS server can use the private key on every platform.
        return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pfx), null);
    }
}
