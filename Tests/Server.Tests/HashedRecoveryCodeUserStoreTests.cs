using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using System.Threading.Tasks;
using Zepwire.Server.Data;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Tests;

[TestClass]
public class HashedRecoveryCodeUserStoreTests
{
    private sealed class TestHostEnvironment : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = string.Empty;
        public IFileProvider WebRootFileProvider { get; set; } = default!;
        public string ApplicationName { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = default!;
        public string ContentRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = "Development";
    }

    private sealed class RecoveryTestDbContext : AppDb
    {
        public RecoveryTestDbContext()
            : base(new TestHostEnvironment(), null)
        {
        }

        protected override void OnConfiguring(DbContextOptionsBuilder options)
        {
            options.UseInMemoryDatabase("ZepwireRecoveryTests-" + Guid.NewGuid());
            base.OnConfiguring(options);
        }
    }

    private static (RecoveryTestDbContext Db, HashedRecoveryCodeUserStore Store, ZepwireUser User) CreateStore()
    {
        var db = new RecoveryTestDbContext();
        db.Database.EnsureCreated();
        var user = new ZepwireUser { Id = "user-1", UserName = "u1@test.com", OrganizationID = "org-1" };
        db.Users.Add(user);
        db.SaveChanges();
        var store = new HashedRecoveryCodeUserStore(db, new IdentityErrorDescriber());
        return (db, store, user);
    }

    private static string GetStoredRecoveryValue(RecoveryTestDbContext db)
        => db.UserTokens.Single(t => t.Name == "RecoveryCodes").Value ?? string.Empty;

    [TestMethod]
    public async Task ReplaceCodes_StoresHashesNotPlainCodes()
    {
        var (db, store, user) = CreateStore();
        var codes = new[] { "abcd1234-56", "efgh7890-12" };

        await store.ReplaceCodesAsync(user, codes);

        var stored = GetStoredRecoveryValue(db);
        var segments = stored.Split(';');
        Assert.AreEqual(2, segments.Length);
        foreach (var segment in segments)
        {
            Assert.IsTrue(HashedRecoveryCodeUserStore.IsHashed(segment), $"Segment '{segment}' is not a 64-char hash.");
            Assert.IsFalse(codes.Contains(segment), "Stored value contains a plain recovery code.");
        }
    }

    [TestMethod]
    public async Task RedeemCode_AcceptsHashedCodeWithFormatting()
    {
        var (db, store, user) = CreateStore();
        await store.ReplaceCodesAsync(user, new[] { "abcd1234-56", "efgh7890-12" });

        // User types the code lower-case without the dash.
        Assert.IsTrue(await store.RedeemCodeAsync(user, "abcd123456"));
        Assert.AreEqual(1, await store.CountCodesAsync(user));
    }

    [TestMethod]
    public async Task RedeemCode_LegacyPlainRow_RedeemsAndRehashesRemaining()
    {
        var (db, store, user) = CreateStore();

        // Simulate a pre-hashing row: plain codes joined by ';'.
        db.UserTokens.Add(new IdentityUserToken<string>
        {
            UserId = user.Id,
            LoginProvider = "[AspNetUserStore]",
            Name = "RecoveryCodes",
            Value = "abcd1234-56;efgh7890-12"
        });
        db.SaveChanges();

        Assert.IsTrue(await store.RedeemCodeAsync(user, "abcd1234-56"));

        var stored = GetStoredRecoveryValue(db);
        var segments = stored.Split(';');
        Assert.AreEqual(1, segments.Length);
        Assert.IsTrue(HashedRecoveryCodeUserStore.IsHashed(segments[0]), "Remaining legacy code was not re-hashed.");
    }

    [TestMethod]
    public async Task RedeemCode_WrongCode_ReturnsFalse()
    {
        var (db, store, user) = CreateStore();
        await store.ReplaceCodesAsync(user, new[] { "abcd1234-56" });

        Assert.IsFalse(await store.RedeemCodeAsync(user, "zzzz9999-99"));
        Assert.AreEqual(1, await store.CountCodesAsync(user));
    }
}
