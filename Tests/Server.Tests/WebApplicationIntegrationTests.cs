using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Zepwire.Server.Data;
using Zepwire.Server.Services;
using Zepwire.Shared;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Enums;
using Zepwire.Shared.Models;

namespace Zepwire.Server.Tests;

public sealed class ZepwireWebAppFactory : WebApplicationFactory<Program>
{
    private readonly string _tempDbPath = Path.Combine(
        Path.GetTempPath(),
        $"zepwire_waf_{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("ApplicationOptions:DbProvider", "SQLite");
        builder.UseSetting("ConnectionStrings:SQLite", $"DataSource={_tempDbPath}");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            try
            {
                if (File.Exists(_tempDbPath)) File.Delete(_tempDbPath);
                if (File.Exists(_tempDbPath + "-wal")) File.Delete(_tempDbPath + "-wal");
                if (File.Exists(_tempDbPath + "-shm")) File.Delete(_tempDbPath + "-shm");
            }
            catch
            {
                // Best-effort cleanup of temp test database.
            }
        }
    }
}

[TestClass]
public class WebApplicationIntegrationTests
{
    private static ZepwireWebAppFactory _factory = null!;
    private static HttpClient _client = null!;

    [ClassInitialize]
    public static void ClassInit(TestContext _)
    {
        _factory = new ZepwireWebAppFactory();
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
    }

    [ClassCleanup]
    public static void ClassCleanup()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [TestMethod]
    public async Task ProductionPipeline_EnforcesSecurityHeaders_AndBlocksDevCorsOrigin()
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "/health");
        req.Headers.Add("Origin", "http://localhost:5173");

        var res = await _client.SendAsync(req);
        Assert.AreEqual(HttpStatusCode.OK, res.StatusCode);

        Assert.IsTrue(res.Headers.TryGetValues("X-Frame-Options", out var xfo) && xfo.Contains("SAMEORIGIN"));
        Assert.IsTrue(res.Headers.TryGetValues("X-Content-Type-Options", out var xcto) && xcto.Contains("nosniff"));
        Assert.IsTrue(res.Headers.Contains("Content-Security-Policy"));
        Assert.IsFalse(res.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [TestMethod]
    public async Task UnauthenticatedRequests_AcrossProtectedEndpointsAndHubs_AreRejected()
    {
        var protectedGets = new[]
        {
            "/api/Devices",
            "/api/ApiKeys",
            "/api/OrganizationManagement/GetOrganizationUsers",
            "/api/ScriptsApi/devices",
            "/api/SelfServiceApps?deviceId=dev-1",
            "/api/Mdm/devices",
            "/api/ServerConfig",
            "/api/Webhook/any-org",
            "/api/Patch/any-org",
            "/api/Remediation/any-org"
        };

        foreach (var path in protectedGets)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, path);
            req.Headers.Add("X-Requested-With", "XMLHttpRequest");
            var res = await _client.SendAsync(req);
            Assert.IsTrue(
                res.StatusCode == HttpStatusCode.Unauthorized || res.StatusCode == HttpStatusCode.Forbidden,
                $"Expected 401/403 for unauthenticated GET {path}, got {(int)res.StatusCode}");
        }

        // ViewerHub requires authenticated user cookie -> challenges with 302 Login redirect or 401/403
        using (var hubReq = new HttpRequestMessage(HttpMethod.Post, "/hubs/viewer/negotiate?negotiateVersion=1"))
        {
            var hubRes = await _client.SendAsync(hubReq);
            Assert.IsTrue(
                hubRes.StatusCode == HttpStatusCode.Redirect ||
                hubRes.StatusCode == HttpStatusCode.Unauthorized ||
                hubRes.StatusCode == HttpStatusCode.Forbidden,
                $"Expected auth challenge for /hubs/viewer/negotiate, got {(int)hubRes.StatusCode}");
        }

        // Unauthenticated MDM checkin without signed token or certificate
        using var mdmReq = new HttpRequestMessage(HttpMethod.Put, "/api/Mdm/checkin");
        mdmReq.Content = new StringContent("<plist><dict><key>MessageType</key><string>Authenticate</string><key>UDID</key><string>test-udid</string></dict></plist>");
        var mdmRes = await _client.SendAsync(mdmReq);
        Assert.AreEqual(HttpStatusCode.Unauthorized, mdmRes.StatusCode);

        // Unauthenticated SelfService install & icon sync
        using var installReq = new HttpRequestMessage(HttpMethod.Post, "/api/SelfServiceApps/install")
        {
            Content = JsonContent.Create(new { DeviceId = "dev-1", Name = "App" })
        };
        installReq.Headers.Add("X-Requested-With", "XMLHttpRequest");
        var installRes = await _client.SendAsync(installReq);
        Assert.IsTrue(
            installRes.StatusCode == HttpStatusCode.Unauthorized ||
            installRes.StatusCode == HttpStatusCode.Forbidden ||
            installRes.StatusCode == HttpStatusCode.NotFound);

        using var viewerReq = new HttpRequestMessage(HttpMethod.Get, "/Viewer");
        var viewerRes = await _client.SendAsync(viewerReq);
        Assert.AreEqual(HttpStatusCode.Redirect, viewerRes.StatusCode);
    }

    [TestMethod]
    public async Task ApiKey_EnforcesScope_Expiry_AndCrossTenantIsolation_ThroughRealMiddleware()
    {
        using var scope = _factory.Services.CreateScope();
        var dataService = scope.ServiceProvider.GetRequiredService<IDataService>();
        var settings = await dataService.GetSettings();
        settings.AllowApiLogin = true;
        settings.MaxOrganizationCount = 10;
        await dataService.SaveSettings(settings);

        var org1 = (await dataService.CreateOrganization("WafOrg1", null)).Value!;
        var org2 = (await dataService.CreateOrganization("WafOrg2", null)).Value!;

        var org1Admin = new ZepwireUser
        {
            UserName = $"waf_admin1_{Guid.NewGuid():N}@test.com",
            Email = $"waf_admin1_{Guid.NewGuid():N}@test.com",
            OrganizationID = org1.ID,
            IsAdministrator = true,
            IsServerAdmin = false,
            UserOptions = new ZepwireUserOptions { Role = "MSP Administrator" }
        };
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ZepwireUser>>();
        Assert.IsTrue((await userManager.CreateAsync(org1Admin)).Succeeded);

        // Seed a device in Org2 so cross-tenant probes have a real target
        using (var db = scope.ServiceProvider.GetRequiredService<IAppDbFactory>().GetContext())
        {
            db.Devices.Add(new Device
            {
                ID = "org2-device-1",
                DeviceName = "Org2Target",
                OrganizationID = org2.ID
            });
            await db.SaveChangesAsync();
        }

        // 1. Read-only scoped API key for Org1
        const string readSecret = "ReadOnlySecret_12345678901234567890123456789012";
        var readHash = new PasswordHasher<string>().HashPassword(string.Empty, readSecret);
        var readToken = (await dataService.CreateApiToken(
            org1Admin.UserName!,
            "ReadKey",
            readHash,
            org1.ID,
            ApiTokenScope.DevicesRead,
            DateTimeOffset.UtcNow.AddDays(7))).Value!;

        // Allowed: GET /api/Devices with valid read key (even if attacker spoofs X-OrganizationId: org2.ID)
        using (var req = new HttpRequestMessage(HttpMethod.Get, "/api/Devices"))
        {
            req.Headers.Add(AppConstants.ApiKeyHeaderName, $"{readToken.ID}:{readSecret}");
            req.Headers.Add("X-OrganizationId", org2.ID);
            var res = await _client.SendAsync(req);
            Assert.AreEqual(HttpStatusCode.OK, res.StatusCode);
            var body = await res.Content.ReadAsStringAsync();
            Assert.IsFalse(body.Contains("org2-device-1"), "Spoofed X-OrganizationId must not leak Org2 devices.");
        }

        // Denied: DevicesRead key cannot invoke device-write/software mutation routes
        using (var req = new HttpRequestMessage(HttpMethod.Delete, "/api/Devices/org2-device-1"))
        {
            req.Headers.Add(AppConstants.ApiKeyHeaderName, $"{readToken.ID}:{readSecret}");
            req.Headers.Add("X-Requested-With", "XMLHttpRequest");
            var res = await _client.SendAsync(req);
            Assert.AreEqual(HttpStatusCode.Forbidden, res.StatusCode);
        }

        // 2. FullAccess key for Org1 still cannot access Org2 via cross-tenant {orgId} routes
        const string fullSecret = "FullOrg1Secret_12345678901234567890123456789012";
        var fullHash = new PasswordHasher<string>().HashPassword(string.Empty, fullSecret);
        var fullToken = (await dataService.CreateApiToken(
            org1Admin.UserName!,
            "FullKey",
            fullHash,
            org1.ID,
            ApiTokenScope.FullAccess,
            DateTimeOffset.UtcNow.AddDays(7))).Value!;

        using (var req = new HttpRequestMessage(HttpMethod.Get, $"/api/Webhook/{org2.ID}"))
        {
            req.Headers.Add(AppConstants.ApiKeyHeaderName, $"{fullToken.ID}:{fullSecret}");
            var res = await _client.SendAsync(req);
            Assert.AreEqual(HttpStatusCode.Forbidden, res.StatusCode);
        }

        using (var req = new HttpRequestMessage(HttpMethod.Delete, "/api/Devices/org2-device-1"))
        {
            req.Headers.Add(AppConstants.ApiKeyHeaderName, $"{fullToken.ID}:{fullSecret}");
            req.Headers.Add("X-Requested-With", "XMLHttpRequest");
            var res = await _client.SendAsync(req);
            Assert.IsTrue(
                res.StatusCode == HttpStatusCode.NotFound || res.StatusCode == HttpStatusCode.Forbidden,
                $"Org1 key must not delete Org2 device, got {(int)res.StatusCode}");
        }

        // 3. Expired key is rejected with 401/403
        const string expiredSecret = "ExpiredSecret_12345678901234567890123456789012";
        var expiredHash = new PasswordHasher<string>().HashPassword(string.Empty, expiredSecret);
        var expiredToken = (await dataService.CreateApiToken(
            org1Admin.UserName!,
            "ExpiredKey",
            expiredHash,
            org1.ID,
            ApiTokenScope.FullAccess,
            DateTimeOffset.UtcNow.AddMinutes(-5))).Value!;

        using (var req = new HttpRequestMessage(HttpMethod.Get, "/api/Devices"))
        {
            req.Headers.Add(AppConstants.ApiKeyHeaderName, $"{expiredToken.ID}:{expiredSecret}");
            var res = await _client.SendAsync(req);
            Assert.IsTrue(
                res.StatusCode == HttpStatusCode.Unauthorized || res.StatusCode == HttpStatusCode.Forbidden);
        }
    }
}
