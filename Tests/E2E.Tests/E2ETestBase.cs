using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Zepwire.Server.API;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Models;
using Zepwire.Shared.Services;

namespace Zepwire.E2E.Tests;

public abstract class E2ETestBase
{
    protected static WebApplication? WebApp;
    protected IServiceProvider Services => WebApp?.Services ?? throw new InvalidOperationException("WebApp not initialized");
    protected IDataService DataService = null!;
    protected IAppDbFactory AppDbFactory = null!;
    protected UserManager<ZepwireUser> UserManager = null!;

    public Organization Org1 { get; private set; } = null!;
    public Organization Org2 { get; private set; } = null!;
    public Organization Org3Child { get; private set; } = null!;
    public Organization Org4External { get; private set; } = null!;

    public ZepwireUser Org1Admin { get; private set; } = null!;
    public ZepwireUser Org1User { get; private set; } = null!;
    public ZepwireUser Org2Admin { get; private set; } = null!;
    public ZepwireUser Org2User { get; private set; } = null!;
    public ZepwireUser ServerAdmin { get; private set; } = null!;

    [TestInitialize]
    public virtual async Task BaseSetup()
    {
        if (WebApp is null)
        {
            var builder = WebApplication.CreateBuilder();

            var appSettings = new Dictionary<string, string?>
            {
                ["ApplicationOptions:DbProvider"] = "inmemory"
            };
            builder.Configuration.AddInMemoryCollection(appSettings);

            builder.Services.AddDbContext<AppDb, TestingDbContext>(
                contextLifetime: ServiceLifetime.Transient,
                optionsLifetime: ServiceLifetime.Transient);

            builder.Services
                .AddIdentity<ZepwireUser, IdentityRole>(options => options.Stores.MaxLengthForKeys = 128)
                .AddEntityFrameworkStores<AppDb>()
                .AddDefaultTokenProviders();

            builder.Services.AddTransient<IAppDbFactory, AppDbFactory>();
            builder.Services.AddTransient<IDataService, DataService>();
            builder.Services.AddTransient<IEmailSenderEx, EmailSenderEx>();
            builder.Services.AddSingleton<IObjectStorageService, LocalObjectStorageService>();
            builder.Services.AddScoped<IAlertService, AlertService>();
            builder.Services.AddSingleton(new Mock<IWebhookDispatcherService>().Object);
            builder.Services.AddSingleton(new Mock<IRemediationDispatcherService>().Object);

            WebApp = builder.Build();
        }

        AppDbFactory = Services.GetRequiredService<IAppDbFactory>();
        DataService = Services.GetRequiredService<IDataService>();

        // Recreate database for complete test isolation
        using (var db = AppDbFactory.GetContext())
        {
            db.Database.EnsureDeleted();
            db.Database.EnsureCreated();
        }

        using var scope = Services.CreateScope();
        UserManager = scope.ServiceProvider.GetRequiredService<UserManager<ZepwireUser>>();

        // Seed Organizations
        Org1 = new Organization { OrganizationName = "Organization Alpha" };
        Org2 = new Organization { OrganizationName = "Organization Beta" };
        Org3Child = new Organization { OrganizationName = "Child Org 3" };
        Org4External = new Organization { OrganizationName = "External Org 4" };

        using (var db = AppDbFactory.GetContext())
        {
            db.Organizations.AddRange(Org1, Org2, Org4External);
            await db.SaveChangesAsync();

            // Set Org3 as Child of Org1
            Org3Child.ParentOrganizationId = Org1.ID;
            db.Organizations.Add(Org3Child);

            // Seed Branding info
            db.BrandingInfos.Add(new BrandingInfo { OrganizationId = Org1.ID, Product = "Alpha Brand" });
            db.BrandingInfos.Add(new BrandingInfo { OrganizationId = Org2.ID, Product = "Beta Brand" });
            db.BrandingInfos.Add(new BrandingInfo { OrganizationId = Org3Child.ID, Product = "Child Brand" });
            db.BrandingInfos.Add(new BrandingInfo { OrganizationId = Org4External.ID, Product = "External Brand" });
            await db.SaveChangesAsync();
        }

        // Seed Users. F-07: Require2FA defaults on, so the authorization
        // filter blocks non-enrolled users; fixtures simulate fully onboarded
        // operators (TwoFactorEnabled = true).
        Org1Admin = new ZepwireUser
        {
            UserName = "org1admin@test.com",
            Email = "org1admin@test.com",
            IsAdministrator = true,
            IsServerAdmin = false,
            TwoFactorEnabled = true,
            OrganizationID = Org1.ID,
            UserOptions = new ZepwireUserOptions { Role = "MSP Administrator" }
        };
        await UserManager.CreateAsync(Org1Admin);

        Org1User = new ZepwireUser
        {
            UserName = "org1tech@test.com",
            Email = "org1tech@test.com",
            IsAdministrator = false,
            IsServerAdmin = false,
            TwoFactorEnabled = true,
            OrganizationID = Org1.ID,
            UserOptions = new ZepwireUserOptions { Role = "Support Technician" }
        };
        await UserManager.CreateAsync(Org1User);

        Org2Admin = new ZepwireUser
        {
            UserName = "org2admin@test.com",
            Email = "org2admin@test.com",
            IsAdministrator = true,
            IsServerAdmin = false,
            TwoFactorEnabled = true,
            OrganizationID = Org2.ID,
            UserOptions = new ZepwireUserOptions { Role = "IT Administrator" }
        };
        await UserManager.CreateAsync(Org2Admin);

        Org2User = new ZepwireUser
        {
            UserName = "org2tech@test.com",
            Email = "org2tech@test.com",
            IsAdministrator = false,
            IsServerAdmin = false,
            TwoFactorEnabled = true,
            OrganizationID = Org2.ID,
            UserOptions = new ZepwireUserOptions { Role = "Support Technician" }
        };
        await UserManager.CreateAsync(Org2User);

        ServerAdmin = new ZepwireUser
        {
            UserName = "superadmin@test.com",
            Email = "superadmin@test.com",
            IsAdministrator = true,
            IsServerAdmin = true,
            TwoFactorEnabled = true,
            OrganizationID = Org1.ID,
            UserOptions = new ZepwireUserOptions { Role = "Server Administrator" }
        };
        await UserManager.CreateAsync(ServerAdmin);
    }

    [TestCleanup]
    public virtual void BaseCleanup()
    {
        using var db = AppDbFactory.GetContext();
        db.Database.EnsureDeleted();
    }

    protected HttpContext CreateHttpContext(ZepwireUser? user, string? xOrgHeader = null, string path = "/", string method = "GET")
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.Method = method;

        if (!string.IsNullOrEmpty(xOrgHeader))
        {
            context.Request.Headers["X-OrganizationId"] = xOrgHeader;
        }

        if (user is not null)
        {
            var identity = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Name, user.UserName ?? string.Empty),
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim("OrganizationID", user.OrganizationID)
            }, "TestAuth");

            context.User = new ClaimsPrincipal(identity);
        }
        else
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity());
        }

        return context;
    }

    protected async Task<IActionResult?> RunAuthorizationFilterAsync(HttpContext httpContext, string path)
    {
        httpContext.Request.Path = path;
        var logger = new Mock<ILogger<ApiAuthorizationFilter>>();
        var filter = new ApiAuthorizationFilter(DataService, logger.Object);

        var actionContext = new ActionContext(
            httpContext,
            new RouteData(),
            new ActionDescriptor());

        var filterContext = new AuthorizationFilterContext(actionContext, new List<IFilterMetadata>());
        await filter.OnAuthorizationAsync(filterContext);

        return filterContext.Result;
    }

    protected ApiKeysController CreateApiKeysController(HttpContext httpContext)
    {
        var logger = new Mock<ILogger<ApiKeysController>>();
        return new ApiKeysController(DataService, logger.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = httpContext
            }
        };
    }

    protected BrandingController CreateBrandingController(HttpContext httpContext)
    {
        var logger = new Mock<ILogger<BrandingController>>();
        return new BrandingController(DataService, logger.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = httpContext
            }
        };
    }

    protected static string GetAnonymousProperty(object? obj, string propertyName)
    {
        if (obj is null) return string.Empty;
        var prop = obj.GetType().GetProperty(propertyName);
        return prop?.GetValue(obj)?.ToString() ?? string.Empty;
    }

    protected IFormFile CreateMockFormFile(string fileName, byte[] content, string contentType = "image/png")
    {
        var stream = new MemoryStream(content);
        var mockFile = new Mock<IFormFile>();
        mockFile.Setup(f => f.FileName).Returns(fileName);
        mockFile.Setup(f => f.Length).Returns(content.Length);
        mockFile.Setup(f => f.ContentType).Returns(contentType);
        mockFile.Setup(f => f.OpenReadStream()).Returns(stream);
        mockFile.Setup(f => f.CopyToAsync(It.IsAny<Stream>(), default))
            .Returns<Stream, System.Threading.CancellationToken>((target, _) =>
            {
                target.Write(content, 0, content.Length);
                return Task.CompletedTask;
            });

        return mockFile.Object;
    }

    // Standard valid 1x1 PNG header signature: 89 50 4E 47 0D 0A 1A 0A
    protected static readonly byte[] ValidPngBytes = new byte[]
    {
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
        0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
        0x89, 0x00, 0x00, 0x00, 0x0A, 0x49, 0x44, 0x41,
        0x54, 0x78, 0x9C, 0x63, 0x00, 0x01, 0x00, 0x00,
        0x05, 0x00, 0x01, 0x0D, 0x0A, 0x2D, 0xB4, 0x00,
        0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE,
        0x42, 0x60, 0x82
    };
}
