using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Zepwire.Server.API;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Server.Tests.Mocks;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Interfaces;
using Zepwire.Shared.Models;
using Zepwire.Shared.Primitives;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace Zepwire.Server.Tests;

[TestClass]
public class SelfServiceAppsControllerTests
{
    private TestData _testData = null!;
    private IAppDbFactory _appDbFactory = null!;
    private IDataService _dataService = null!;
    private Mock<ILogger<SelfServiceAppsController>> _loggerMock = null!;
    private HubContextFixture<AgentHub, IAgentHubClient> _hubContextFixture = null!;
    private Mock<IAgentHubSessionCache> _agentSessionCacheMock = null!;
    private Mock<IWebHostEnvironment> _envMock = null!;
    private Mock<IAuthService> _authServiceMock = null!;
    private SelfServiceAppsController _controller = null!;
    private DefaultHttpContext _httpContext = null!;

    [TestInitialize]
    public async Task Init()
    {
        _testData = new TestData();
        await _testData.Init();

        _appDbFactory = IoCActivator.ServiceProvider.GetRequiredService<IAppDbFactory>();
        _dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
        _loggerMock = new Mock<ILogger<SelfServiceAppsController>>();
        _hubContextFixture = new HubContextFixture<AgentHub, IAgentHubClient>();
        _agentSessionCacheMock = new Mock<IAgentHubSessionCache>();
        _envMock = new Mock<IWebHostEnvironment>();
        _authServiceMock = new Mock<IAuthService>();

        _httpContext = new DefaultHttpContext();
        _httpContext.Request.Scheme = "https";
        _httpContext.Request.Host = new HostString("rmm.example.com");

        _controller = new SelfServiceAppsController(
            _appDbFactory,
            _loggerMock.Object,
            _hubContextFixture.HubContextMock.Object,
            _agentSessionCacheMock.Object,
            _envMock.Object,
            _authServiceMock.Object,
            _dataService,
            new Mock<IDistributedCache>().Object,
            new Mock<ISelfServiceWorkflowService>().Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = _httpContext
            }
        };
    }

    [TestMethod]
    public async Task InstallApp_MissingDeviceId_ReturnsBadRequest()
    {
        var request = new SelfServiceInstallRequest
        {
            DeviceId = "",
            AppId = "app-1"
        };

        var result = await _controller.InstallApp(request);

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        var badReq = (BadRequestObjectResult)result;
        Assert.AreEqual("DeviceId is required.", badReq.Value);
    }

    [TestMethod]
    public async Task InstallApp_MissingAppIdAndName_ReturnsBadRequest()
    {
        var request = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            AppId = "",
            Name = ""
        };

        var result = await _controller.InstallApp(request);

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        var badReq = (BadRequestObjectResult)result;
        Assert.AreEqual("Either AppId or application Name is required.", badReq.Value);
    }

    [TestMethod]
    public async Task InstallApp_UnauthenticatedNonExistentDevice_ReturnsNotFound()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Fail<ZepwireUser>("Unauthenticated"));

        var request = new SelfServiceInstallRequest
        {
            DeviceId = "non-existent-device-id",
            AppId = "app-1"
        };

        var result = await _controller.InstallApp(request);

        Assert.IsInstanceOfType(result, typeof(NotFoundObjectResult));
        var notFound = (NotFoundObjectResult)result;
        Assert.AreEqual("Target device not found.", notFound.Value);
    }

    [TestMethod]
    public async Task InstallApp_CrossTenantDevice_ReturnsForbidden()
    {
        // Authenticated technician from Org1 attempting to access device in Org2
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var request = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org2Device1.ID,
            AppId = "app-1"
        };

        var result = await _controller.InstallApp(request);

        Assert.IsInstanceOfType(result, typeof(ObjectResult));
        var objResult = (ObjectResult)result;
        Assert.AreEqual(StatusCodes.Status403Forbidden, objResult.StatusCode);
        Assert.AreEqual("Access denied to target device.", objResult.Value);
    }

    [TestMethod]
    public async Task InstallApp_CrossTenantApp_ReturnsForbidden()
    {
        // Org1 technician targets Org1 device, but app belongs to Org2
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var crossTenantApp = new SelfServiceApp
        {
            ID = Guid.NewGuid().ToString(),
            Name = "Org2ExclusiveApp",
            OrganizationID = _testData.Org2Id,
            DownloadUrl = "https://example.com/org2app.exe",
            SHA256Hash = "aabbccddeeff00112233445566778899aabbccddeeff00112233445566778899"
        };

        using (var db = _appDbFactory.GetContext())
        {
            await db.SelfServiceApps.AddAsync(crossTenantApp);
            await db.SaveChangesAsync();
        }

        var request = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            AppId = crossTenantApp.ID
        };

        var result = await _controller.InstallApp(request);

        Assert.IsInstanceOfType(result, typeof(ObjectResult));
        var objResult = (ObjectResult)result;
        Assert.AreEqual(StatusCodes.Status403Forbidden, objResult.StatusCode);
        Assert.AreEqual("Application is not authorized for this device organization.", objResult.Value);
    }

    [TestMethod]
    public async Task InstallApp_NonExistentApp_ReturnsNotFound()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var request = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            AppId = "non-existent-app-id"
        };

        var result = await _controller.InstallApp(request);

        Assert.IsInstanceOfType(result, typeof(NotFoundObjectResult));
        var notFound = (NotFoundObjectResult)result;
        Assert.AreEqual("Requested self-service application is not available in the catalog.", notFound.Value);
    }

    [TestMethod]
    public async Task InstallApp_ArbitraryUrlPayload_UsesCatalogUrlNotClientUrl()
    {
        // RCE prevention test: client attempts to provide attacker URL and hash.
        // Controller MUST discard client URL/hash and dispatch catalog URL and hash.
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var catalogApp = new SelfServiceApp
        {
            ID = Guid.NewGuid().ToString(),
            Name = "LegitSoftware",
            OrganizationID = _testData.Org1Id,
            DownloadUrl = "https://trusted-cdn.internal/legit.exe",
            SHA256Hash = "1111222233334444555566667777888899990000aaaabbbbccccddddeeeeffff"
        };

        using (var db = _appDbFactory.GetContext())
        {
            await db.SelfServiceApps.AddAsync(catalogApp);
            await db.SaveChangesAsync();
        }

        string? connectionId = "agent-signalr-conn-1";
        _agentSessionCacheMock
            .Setup(s => s.TryGetConnectionId(_testData.Org1Device1.ID, out connectionId))
            .Returns(true);

        var request = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            AppId = catalogApp.ID,
            Name = "AttackerCustomName",
            DownloadUrl = "http://attacker-controlled.site/malware.exe",
            SHA256Hash = "attacker_evil_hash"
        };

        var result = await _controller.InstallApp(request);

        Assert.IsInstanceOfType(result, typeof(OkObjectResult));
        _hubContextFixture.SingleClientProxyMock.Verify(
            c => c.InstallSelfServiceApp(catalogApp.Name, catalogApp.DownloadUrl, catalogApp.SHA256Hash),
            Times.Once);

        _hubContextFixture.SingleClientProxyMock.Verify(
            c => c.InstallSelfServiceApp(It.IsAny<string>(), It.Is<string>(u => u.Contains("attacker-controlled")), It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public async Task InstallApp_RelativeCatalogUrl_ExpandsWithServerBaseUrl()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var catalogApp = new SelfServiceApp
        {
            ID = Guid.NewGuid().ToString(),
            Name = "LocalHostedTool",
            OrganizationID = _testData.Org1Id,
            DownloadUrl = "/Content/SelfServiceInstallers/org1/tool.exe",
            SHA256Hash = "aabbccddeeff00112233445566778899aabbccddeeff00112233445566778899"
        };

        using (var db = _appDbFactory.GetContext())
        {
            await db.SelfServiceApps.AddAsync(catalogApp);
            await db.SaveChangesAsync();
        }

        string? connectionId = "agent-conn-local";
        _agentSessionCacheMock
            .Setup(s => s.TryGetConnectionId(_testData.Org1Device1.ID, out connectionId))
            .Returns(true);

        var request = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            AppId = catalogApp.ID
        };

        var result = await _controller.InstallApp(request);

        Assert.IsInstanceOfType(result, typeof(OkObjectResult));
        var expectedAbsoluteUrl = "https://rmm.example.com/Content/SelfServiceInstallers/org1/tool.exe";
        _hubContextFixture.SingleClientProxyMock.Verify(
            c => c.InstallSelfServiceApp(catalogApp.Name, expectedAbsoluteUrl, catalogApp.SHA256Hash),
            Times.Once);
    }

    [TestMethod]
    public async Task InstallApp_MissingIntegrityMetadata_ReturnsInternalServerError()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var appMissingHash = new SelfServiceApp
        {
            ID = Guid.NewGuid().ToString(),
            Name = "AppWithoutHash",
            OrganizationID = _testData.Org1Id,
            DownloadUrl = "/Content/SelfServiceInstallers/tool.exe",
            SHA256Hash = null
        };

        using (var db = _appDbFactory.GetContext())
        {
            await db.SelfServiceApps.AddAsync(appMissingHash);
            await db.SaveChangesAsync();
        }

        var request = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            AppId = appMissingHash.ID
        };

        var result = await _controller.InstallApp(request);

        Assert.IsInstanceOfType(result, typeof(ObjectResult));
        var objResult = (ObjectResult)result;
        Assert.AreEqual(StatusCodes.Status500InternalServerError, objResult.StatusCode);
        Assert.AreEqual("Application catalog record is missing required integrity metadata.", objResult.Value);
    }

    [TestMethod]
    public async Task InstallApp_OfflineAgent_ReturnsNotFound()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var catalogApp = new SelfServiceApp
        {
            ID = Guid.NewGuid().ToString(),
            Name = "AppForOfflineAgent",
            OrganizationID = _testData.Org1Id,
            DownloadUrl = "https://example.com/tool.exe",
            SHA256Hash = "aabbccddeeff00112233445566778899aabbccddeeff00112233445566778899"
        };

        using (var db = _appDbFactory.GetContext())
        {
            await db.SelfServiceApps.AddAsync(catalogApp);
            await db.SaveChangesAsync();
        }

        string? connectionId = string.Empty;
        _agentSessionCacheMock
            .Setup(s => s.TryGetConnectionId(_testData.Org1Device1.ID, out connectionId))
            .Returns(false);

        var request = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            AppId = catalogApp.ID
        };

        var result = await _controller.InstallApp(request);

        Assert.IsInstanceOfType(result, typeof(NotFoundObjectResult));
        var notFound = (NotFoundObjectResult)result;
        Assert.AreEqual("Agent is offline or not found.", notFound.Value);
    }

    [TestMethod]
    public async Task InstallApp_WorkstationInvalidVerificationToken_ReturnsForbidden()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Fail<ZepwireUser>("Unauthenticated"));

        using (var db = _appDbFactory.GetContext())
        {
            var device = await db.Devices.FindAsync(_testData.Org1Device1.ID);
            Assert.IsNotNull(device);
            device.ServerVerificationToken = "ValidToken123";
            await db.SaveChangesAsync();
        }

        _httpContext.Request.Headers["X-Device-Verification-Token"] = "WrongToken456";

        var request = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            Name = "AnyApp"
        };

        var result = await _controller.InstallApp(request);

        Assert.IsInstanceOfType(result, typeof(ObjectResult));
        var objResult = (ObjectResult)result;
        Assert.AreEqual(StatusCodes.Status403Forbidden, objResult.StatusCode);
        Assert.AreEqual("Invalid device verification credentials.", objResult.Value);
    }

    [TestMethod]
    public async Task InstallApp_WorkstationValidVerificationToken_Succeeds()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Fail<ZepwireUser>("Unauthenticated"));

        var validToken = "AuthenticTokenSecret789";
        using (var db = _appDbFactory.GetContext())
        {
            var device = await db.Devices.FindAsync(_testData.Org1Device1.ID);
            Assert.IsNotNull(device);
            device.ServerVerificationToken = validToken;

            var app = new SelfServiceApp
            {
                ID = Guid.NewGuid().ToString(),
                Name = "SelfServiceUtil",
                OrganizationID = _testData.Org1Id,
                DownloadUrl = "https://example.com/selfserviceutil.exe",
                SHA256Hash = "aabbccddeeff00112233445566778899aabbccddeeff00112233445566778899"
            };
            await db.SelfServiceApps.AddAsync(app);
            await db.SaveChangesAsync();
        }

        _httpContext.Request.Headers["X-Device-Verification-Token"] = validToken;

        string? connectionId = "agent-workstation-conn";
        _agentSessionCacheMock
            .Setup(s => s.TryGetConnectionId(_testData.Org1Device1.ID, out connectionId))
            .Returns(true);

        var request = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            Name = "SelfServiceUtil"
        };

        var result = await _controller.InstallApp(request);

        Assert.IsInstanceOfType(result, typeof(OkObjectResult));
        _hubContextFixture.SingleClientProxyMock.Verify(
            c => c.InstallSelfServiceApp("SelfServiceUtil", "https://example.com/selfserviceutil.exe", "aabbccddeeff00112233445566778899aabbccddeeff00112233445566778899"),
            Times.Once);
    }

    [TestMethod]
    public async Task UninstallApp_MissingDeviceId_ReturnsBadRequest()
    {
        var request = new SelfServiceUninstallRequest
        {
            DeviceId = "",
            AppId = "app-1"
        };

        var result = await _controller.UninstallApp(request);

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        var badReq = (BadRequestObjectResult)result;
        Assert.AreEqual("DeviceId is required.", badReq.Value);
    }

    [TestMethod]
    public async Task UninstallApp_NonExistentDevice_ReturnsNotFound()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Fail<ZepwireUser>("Unauthenticated"));

        var request = new SelfServiceUninstallRequest
        {
            DeviceId = "non-existent-device-id",
            AppId = "app-1"
        };

        var result = await _controller.UninstallApp(request);

        Assert.IsInstanceOfType(result, typeof(NotFoundObjectResult));
        var notFound = (NotFoundObjectResult)result;
        Assert.AreEqual("Target device not found.", notFound.Value);
    }

    [TestMethod]
    public async Task UninstallApp_CrossTenantDevice_ReturnsForbidden()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var request = new SelfServiceUninstallRequest
        {
            DeviceId = _testData.Org2Device1.ID,
            AppId = "app-1"
        };

        var result = await _controller.UninstallApp(request);

        Assert.IsInstanceOfType(result, typeof(ObjectResult));
        var objResult = (ObjectResult)result;
        Assert.AreEqual(StatusCodes.Status403Forbidden, objResult.StatusCode);
        Assert.AreEqual("Access denied to target device.", objResult.Value);
    }

    [TestMethod]
    public async Task UninstallApp_NonExistentApp_ReturnsNotFound()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var request = new SelfServiceUninstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            AppId = "non-existent-app-id"
        };

        var result = await _controller.UninstallApp(request);

        Assert.IsInstanceOfType(result, typeof(NotFoundObjectResult));
        var notFound = (NotFoundObjectResult)result;
        Assert.AreEqual("Requested application record not found.", notFound.Value);
    }

    [TestMethod]
    public async Task UninstallApp_MissingUninstallPath_ReturnsBadRequest()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var appNoUninstall = new SelfServiceApp
        {
            ID = Guid.NewGuid().ToString(),
            Name = "AppWithoutUninstallPath",
            OrganizationID = _testData.Org1Id,
            DownloadUrl = "https://example.com/app.exe",
            SHA256Hash = "aabbccddeeff00112233445566778899aabbccddeeff00112233445566778899",
            UninstallPath = null
        };

        using (var db = _appDbFactory.GetContext())
        {
            await db.SelfServiceApps.AddAsync(appNoUninstall);
            await db.SaveChangesAsync();
        }

        var request = new SelfServiceUninstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            AppId = appNoUninstall.ID
        };

        var result = await _controller.UninstallApp(request);

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        var badReq = (BadRequestObjectResult)result;
        Assert.AreEqual("Application does not define an uninstallation path.", badReq.Value);
    }

    [TestMethod]
    public async Task UninstallApp_Success_DispatchesCatalogParameters()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var app = new SelfServiceApp
        {
            ID = Guid.NewGuid().ToString(),
            Name = "AppToUninstall",
            OrganizationID = _testData.Org1Id,
            DownloadUrl = "https://example.com/app.exe",
            SHA256Hash = "aabbccddeeff00112233445566778899aabbccddeeff00112233445566778899",
            UninstallPath = @"C:\Program Files\App\uninstall.exe",
            UninstallArguments = "/S /SILENT"
        };

        using (var db = _appDbFactory.GetContext())
        {
            await db.SelfServiceApps.AddAsync(app);
            await db.SaveChangesAsync();
        }

        string? connectionId = "agent-uninstall-conn";
        _agentSessionCacheMock
            .Setup(s => s.TryGetConnectionId(_testData.Org1Device1.ID, out connectionId))
            .Returns(true);

        var request = new SelfServiceUninstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            AppId = app.ID,
            UninstallPath = "malicious-client-path.bat",
            UninstallArguments = "malicious arguments"
        };

        var result = await _controller.UninstallApp(request);

        Assert.IsInstanceOfType(result, typeof(OkObjectResult));
        _hubContextFixture.SingleClientProxyMock.Verify(
            c => c.UninstallSelfServiceApp("AppToUninstall", @"C:\Program Files\App\uninstall.exe", "/S /SILENT"),
            Times.Once);

        _hubContextFixture.SingleClientProxyMock.Verify(
            c => c.UninstallSelfServiceApp(It.IsAny<string>(), It.Is<string>(p => p.Contains("malicious")), It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Get_WithDeviceId_FiltersByTargetOSAndArchitecture()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        // Configure Org1Device1 as Apple Silicon Mac, and create Windows / Linux devices
        var macArmDeviceId = Guid.NewGuid().ToString();
        var macIntelDeviceId = Guid.NewGuid().ToString();
        var winX64DeviceId = Guid.NewGuid().ToString();
        var linuxArmDeviceId = Guid.NewGuid().ToString();

        using (var db = _appDbFactory.GetContext())
        {
            db.Devices.AddRange(
                new Device
                {
                    ID = macArmDeviceId,
                    DeviceName = "MacM3",
                    OrganizationID = _testData.Org1Id,
                    Platform = "MacOS",
                    OSArchitecture = System.Runtime.InteropServices.Architecture.Arm64
                },
                new Device
                {
                    ID = macIntelDeviceId,
                    DeviceName = "MacIntel",
                    OrganizationID = _testData.Org1Id,
                    Platform = "MacOS",
                    OSArchitecture = System.Runtime.InteropServices.Architecture.X64
                },
                new Device
                {
                    ID = winX64DeviceId,
                    DeviceName = "WinPC",
                    OrganizationID = _testData.Org1Id,
                    Platform = "Windows",
                    OSArchitecture = System.Runtime.InteropServices.Architecture.X64
                },
                new Device
                {
                    ID = linuxArmDeviceId,
                    DeviceName = "LinuxArm",
                    OrganizationID = _testData.Org1Id,
                    Platform = "Linux",
                    OSArchitecture = System.Runtime.InteropServices.Architecture.Arm64
                });

            db.SelfServiceApps.AddRange(
                new SelfServiceApp
                {
                    ID = Guid.NewGuid().ToString(),
                    Name = "WinOnlyApp",
                    OrganizationID = _testData.Org1Id,
                    DownloadUrl = "https://example.com/win.msi",
                    TargetOS = "Windows",
                    TargetArchitecture = "x64"
                },
                new SelfServiceApp
                {
                    ID = Guid.NewGuid().ToString(),
                    Name = "MacArmApp",
                    OrganizationID = _testData.Org1Id,
                    DownloadUrl = "https://example.com/mac-arm64.dmg",
                    TargetOS = "MacOS",
                    TargetArchitecture = "arm64"
                },
                new SelfServiceApp
                {
                    ID = Guid.NewGuid().ToString(),
                    Name = "MacIntelApp",
                    OrganizationID = _testData.Org1Id,
                    DownloadUrl = "https://example.com/mac-x64.dmg",
                    TargetOS = "MacOS",
                    TargetArchitecture = "x64"
                },
                new SelfServiceApp
                {
                    ID = Guid.NewGuid().ToString(),
                    Name = "MacUniversalApp",
                    OrganizationID = _testData.Org1Id,
                    DownloadUrl = "https://example.com/mac-universal.pkg",
                    TargetOS = "MacOS",
                    TargetArchitecture = "All"
                },
                new SelfServiceApp
                {
                    ID = Guid.NewGuid().ToString(),
                    Name = "LinuxArmApp",
                    OrganizationID = _testData.Org1Id,
                    DownloadUrl = "https://example.com/linux-arm64.deb",
                    TargetOS = "Linux",
                    TargetArchitecture = "arm64"
                },
                new SelfServiceApp
                {
                    ID = Guid.NewGuid().ToString(),
                    Name = "CrossPlatformTool",
                    OrganizationID = _testData.Org1Id,
                    DownloadUrl = "https://example.com/tool.sh",
                    TargetOS = "All",
                    TargetArchitecture = "All"
                });

            await db.SaveChangesAsync();
        }

        // Apple Silicon Mac sees MacArmApp + MacUniversalApp + CrossPlatformTool
        var macArmRes = (await _controller.Get(deviceId: macArmDeviceId)).Value!.Select(a => a.Name).ToList();
        CollectionAssert.Contains(macArmRes, "MacArmApp");
        CollectionAssert.Contains(macArmRes, "MacUniversalApp");
        CollectionAssert.Contains(macArmRes, "CrossPlatformTool");
        CollectionAssert.DoesNotContain(macArmRes, "MacIntelApp");
        CollectionAssert.DoesNotContain(macArmRes, "WinOnlyApp");
        CollectionAssert.DoesNotContain(macArmRes, "LinuxArmApp");

        // Intel Mac sees MacIntelApp + MacUniversalApp + CrossPlatformTool
        var macIntelRes = (await _controller.Get(deviceId: macIntelDeviceId)).Value!.Select(a => a.Name).ToList();
        CollectionAssert.Contains(macIntelRes, "MacIntelApp");
        CollectionAssert.Contains(macIntelRes, "MacUniversalApp");
        CollectionAssert.Contains(macIntelRes, "CrossPlatformTool");
        CollectionAssert.DoesNotContain(macIntelRes, "MacArmApp");
        CollectionAssert.DoesNotContain(macIntelRes, "WinOnlyApp");

        // Windows x64 sees WinOnlyApp + CrossPlatformTool
        var winRes = (await _controller.Get(deviceId: winX64DeviceId)).Value!.Select(a => a.Name).ToList();
        CollectionAssert.Contains(winRes, "WinOnlyApp");
        CollectionAssert.Contains(winRes, "CrossPlatformTool");
        CollectionAssert.DoesNotContain(winRes, "MacArmApp");
        CollectionAssert.DoesNotContain(winRes, "LinuxArmApp");

        // Linux arm64 sees LinuxArmApp + CrossPlatformTool
        var linuxRes = (await _controller.Get(deviceId: linuxArmDeviceId)).Value!.Select(a => a.Name).ToList();
        CollectionAssert.Contains(linuxRes, "LinuxArmApp");
        CollectionAssert.Contains(linuxRes, "CrossPlatformTool");
        CollectionAssert.DoesNotContain(linuxRes, "WinOnlyApp");
        CollectionAssert.DoesNotContain(linuxRes, "MacUniversalApp");

        // Admin Portal call (no deviceId/os/arch) returns ALL apps
        var adminAll = (await _controller.Get(organizationId: _testData.Org1Id)).Value!.Select(a => a.Name).ToList();
        Assert.IsTrue(adminAll.Contains("WinOnlyApp") && adminAll.Contains("MacArmApp") && adminAll.Contains("LinuxArmApp"));
    }

    [TestMethod]
    public async Task Update_PersistsTargetOSAndTargetArchitecture()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var app = new SelfServiceApp
        {
            ID = Guid.NewGuid().ToString(),
            Name = "EditableApp",
            OrganizationID = _testData.Org1Id,
            DownloadUrl = "https://example.com/app.dmg",
            TargetOS = "All",
            TargetArchitecture = "All"
        };

        using (var db = _appDbFactory.GetContext())
        {
            await db.SelfServiceApps.AddAsync(app);
            await db.SaveChangesAsync();
        }

        var updatedPayload = new SelfServiceApp
        {
            Name = "EditableApp",
            Description = "Updated",
            DownloadUrl = "https://example.com/app.dmg",
            Category = "Utility",
            TargetOS = "MacOS",
            TargetArchitecture = "arm64"
        };

        var result = await _controller.Update(app.ID, updatedPayload);
        Assert.IsInstanceOfType(result, typeof(OkObjectResult));

        using (var db = _appDbFactory.GetContext())
        {
            var saved = await db.SelfServiceApps.FindAsync(app.ID);
            Assert.IsNotNull(saved);
            Assert.AreEqual("MacOS", saved.TargetOS);
            Assert.AreEqual("arm64", saved.TargetArchitecture);
        }
    }
}
