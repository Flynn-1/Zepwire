using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Zepwire.Server.Data;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Services;
using System;
using System.Collections.Generic;

[assembly: DoNotParallelize]

namespace Zepwire.Server.Tests;

[TestClass]
public class IoCActivator
{
    public static IServiceProvider ServiceProvider => _webApp?.Services ?? 
        throw new InvalidOperationException("The web application has not been initialized.");
    private static WebApplicationBuilder? _builder;
    private static WebApplication? _webApp;

    [AssemblyInitialize]
    public static void AssemblyInit(TestContext context)
    {
        _builder = WebApplication.CreateBuilder();

        var appSettings = new Dictionary<string, string?>
        {
            ["ApplicationOptions:DbProvider"] = "inmemory"
        };
        _builder.Configuration.AddInMemoryCollection(appSettings);

        _builder.Services.AddDbContext<AppDb, TestingDbContext>(
            contextLifetime: ServiceLifetime.Transient,
            optionsLifetime: ServiceLifetime.Transient);

        _builder.Services.
            AddIdentity<ZepwireUser, IdentityRole>(options => options.Stores.MaxLengthForKeys = 128)
                .AddEntityFrameworkStores<AppDb>()
                .AddDefaultTokenProviders();

        _builder.Services.AddTransient<IAppDbFactory, AppDbFactory>();
        _builder.Services.AddTransient<IDataService, DataService>();
        _builder.Services.AddTransient<IEmailSenderEx, EmailSenderEx>();
        _builder.Services.AddSingleton<IObjectStorageService, LocalObjectStorageService>();
        _builder.Services.AddScoped<IAlertService, AlertService>();
        _builder.Services.AddSingleton(new Moq.Mock<IWebhookDispatcherService>().Object);
        _builder.Services.AddSingleton(new Moq.Mock<IRemediationDispatcherService>().Object);

        _webApp = _builder.Build();
    }
}
