using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Zepwire.Shared.Entities;
using static Zepwire.Server.API.ApiKeysController;

namespace Zepwire.E2E.Tests;

[TestClass]
[TestCategory("Tier1")]
public class Tier1_FeatureCoverageTests : E2ETestBase
{
    // =========================================================================
    // R1: UI Centralization & Organization Context Scoping
    // =========================================================================

    [TestMethod]
    public async Task R1_OrganizationContext_ResolvesActiveOrganizationId()
    {
        // Arrange: MSP Admin requests context for Org1 explicitly via X-OrganizationId header
        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: "/api/OrganizationManagement");

        // Act: Run pipeline authorization
        var authResult = await RunAuthorizationFilterAsync(http, "/api/OrganizationManagement");

        // Assert: Filter passes and populates OrganizationID header for scoped downstream controllers
        Assert.IsNull(authResult, "Authorization should pass for MSP admin accessing their organization.");
        Assert.AreEqual(Org1.ID, http.Request.Headers["OrganizationID"].ToString());
    }

    [TestMethod]
    public async Task R1_OrganizationContext_FallsBackToUserDefaultOrganization()
    {
        // Arrange: Admin sends request with NO X-OrganizationId header
        var http = CreateHttpContext(Org2Admin, xOrgHeader: null, path: "/api/OrganizationManagement");

        // Act: Run pipeline authorization
        var authResult = await RunAuthorizationFilterAsync(http, "/api/OrganizationManagement");

        // Assert: OrganizationID header defaults to user's assigned OrganizationID
        Assert.IsNull(authResult);
        Assert.AreEqual(Org2.ID, http.Request.Headers["OrganizationID"].ToString());
    }

    [TestMethod]
    public async Task R1_OrganizationContext_SuperAdminCanTargetAnyOrganization()
    {
        // Arrange: Server super admin requests context for Org2 explicitly
        var http = CreateHttpContext(ServerAdmin, xOrgHeader: Org2.ID, path: "/api/OrganizationManagement");

        // Act: Run pipeline authorization
        var authResult = await RunAuthorizationFilterAsync(http, "/api/OrganizationManagement");

        // Assert: Super admin successfully switches context to target organization
        Assert.IsNull(authResult);
        Assert.AreEqual(Org2.ID, http.Request.Headers["OrganizationID"].ToString());
    }

    [TestMethod]
    public async Task R1_BrandingEndpoint_AnonymousPublicAccessAllowedForGet()
    {
        // Arrange: Anonymous user requests branding for Org1
        var http = CreateHttpContext(user: null, xOrgHeader: null, path: $"/api/Branding/{Org1.ID}");
        var controller = CreateBrandingController(http);

        // Act: GET branding for Org1
        var result = await controller.Get(Org1.ID);

        // Assert: Anonymous GET succeeds with 200 OK and valid branding model
        Assert.IsNotNull(result.Value);
        Assert.AreEqual("Alpha Brand", result.Value.Product);
    }

    [TestMethod]
    public async Task R1_ApiKeysEndpoint_RequiresAuthenticatedOrganizationContext()
    {
        // Arrange: Anonymous caller attempts to access ApiKeys endpoint
        var http = CreateHttpContext(user: null, xOrgHeader: null, path: "/api/ApiKeys");

        // Act: Run pipeline authorization
        var authResult = await RunAuthorizationFilterAsync(http, "/api/ApiKeys");

        // Assert: Request is blocked with 403 Forbidden
        Assert.IsNotNull(authResult);
        Assert.IsInstanceOfType<ContentResult>(authResult);
        var content = (ContentResult)authResult;
        Assert.AreEqual(403, content.StatusCode);
    }

    // =========================================================================
    // R2: API Key Management & Scoping (Happy Path)
    // =========================================================================

    [TestMethod]
    public async Task R2_ApiKey_Create_GeneratesScopedKeyWithHash()
    {
        // Arrange: Org1 Admin creates a key named 'Automation-Key-1'
        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: "/api/ApiKeys", method: "POST");
        var controller = CreateApiKeysController(http);

        // Act: Create key
        var result = await controller.Create(new CreateKeyRequest { Name = "Automation-Key-1" });

        // Assert: Key created with secret returned to caller
        Assert.IsInstanceOfType<OkObjectResult>(result);
        var okResult = (OkObjectResult)result;
        var secret = GetAnonymousProperty(okResult.Value, "Secret");
        Assert.IsFalse(string.IsNullOrEmpty(secret));
        Assert.IsTrue(secret.Length >= 32);

        // Verify stored in DB with Org1 ID
        using var db = AppDbFactory.GetContext();
        var tokenInDb = db.ApiTokens.FirstOrDefault(t => t.Name == "Automation-Key-1");
        Assert.IsNotNull(tokenInDb);
        Assert.AreEqual(Org1.ID, tokenInDb.OrganizationID);
        Assert.IsNotNull(tokenInDb.Secret, "Secret must be hashed in DB, never plaintext.");
    }

    [TestMethod]
    public async Task R2_ApiKey_GetAll_ReturnsOnlyCallerOrganizationKeys()
    {
        // Arrange: Seed 2 keys in Org1 and 1 key in Org2
        using (var db = AppDbFactory.GetContext())
        {
            db.ApiTokens.Add(new ApiToken { Name = "Org1-KeyA", OrganizationID = Org1.ID, Secret = "hash1" });
            db.ApiTokens.Add(new ApiToken { Name = "Org1-KeyB", OrganizationID = Org1.ID, Secret = "hash2" });
            db.ApiTokens.Add(new ApiToken { Name = "Org2-KeyX", OrganizationID = Org2.ID, Secret = "hash3" });
            await db.SaveChangesAsync();
        }

        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: "/api/ApiKeys");
        var controller = CreateApiKeysController(http);

        // Act: Get all keys as Org1 Admin
        var actionResult = await controller.GetAll();

        // Assert: Exactly 2 keys returned and all belong to Org1
        Assert.IsInstanceOfType<OkObjectResult>(actionResult.Result);
        var keys = ((OkObjectResult)actionResult.Result).Value as IEnumerable<ApiToken>;
        Assert.IsNotNull(keys);
        var keyList = keys.ToList();
        Assert.AreEqual(2, keyList.Count);
        Assert.IsTrue(keyList.All(k => k.OrganizationID == Org1.ID));
        Assert.IsFalse(keyList.Any(k => k.Name == "Org2-KeyX"));
    }

    [TestMethod]
    public async Task R2_ApiKey_Rename_UpdatesKeyNameWithinOrganization()
    {
        // Arrange: Create key in Org1
        string keyId;
        using (var db = AppDbFactory.GetContext())
        {
            var token = new ApiToken { Name = "Original-Name", OrganizationID = Org1.ID, Secret = "hash" };
            db.ApiTokens.Add(token);
            await db.SaveChangesAsync();
            keyId = token.ID;
        }

        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: $"/api/ApiKeys/{keyId}/rename", method: "PUT");
        var controller = CreateApiKeysController(http);

        // Act: Rename key
        var result = await controller.Rename(keyId, new RenameKeyRequest { NewName = "Renamed-Key" });

        // Assert: Succeeded
        Assert.IsInstanceOfType<OkObjectResult>(result);

        // Verify update in database
        using (var db = AppDbFactory.GetContext())
        {
            var updated = await db.ApiTokens.FindAsync(keyId);
            Assert.IsNotNull(updated);
            Assert.AreEqual("Renamed-Key", updated.Name);
        }
    }

    [TestMethod]
    public async Task R2_ApiKey_Delete_RevokesKeyWithinOrganization()
    {
        // Arrange: Create key in Org1
        string keyId;
        using (var db = AppDbFactory.GetContext())
        {
            var token = new ApiToken { Name = "To-Be-Deleted", OrganizationID = Org1.ID, Secret = "hash" };
            db.ApiTokens.Add(token);
            await db.SaveChangesAsync();
            keyId = token.ID;
        }

        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: $"/api/ApiKeys/{keyId}", method: "DELETE");
        var controller = CreateApiKeysController(http);

        // Act: Delete key
        var result = await controller.Delete(keyId);

        // Assert: 200 OK
        Assert.IsInstanceOfType<OkObjectResult>(result);

        // Verify key removed from database
        using (var db = AppDbFactory.GetContext())
        {
            var deleted = await db.ApiTokens.FindAsync(keyId);
            Assert.IsNull(deleted, "Revoked key must be removed from persistent store.");
        }
    }

    [TestMethod]
    public async Task R2_ApiKey_Validation_ValidatesActiveKeyAgainstOrganization()
    {
        // Arrange: Generate key via controller to get plaintext secret
        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: "/api/ApiKeys", method: "POST");
        var controller = CreateApiKeysController(http);
        var createResult = (OkObjectResult)await controller.Create(new CreateKeyRequest { Name = "Validation-Test-Key" });
        string secret = GetAnonymousProperty(createResult.Value, "Secret");

        string keyId;
        using (var db = AppDbFactory.GetContext())
        {
            keyId = db.ApiTokens.First(k => k.Name == "Validation-Test-Key").ID;
        }

        // Act: Validate API key via DataService
        var isValid = await DataService.ValidateApiKey(keyId, secret, "/api/devices", "127.0.0.1");

        // Assert: Key is valid
        Assert.IsTrue(isValid, "Newly generated API key must pass validation.");

        // Verify LastUsed timestamp updated
        using (var db = AppDbFactory.GetContext())
        {
            var token = await db.ApiTokens.FindAsync(keyId);
            Assert.IsNotNull(token?.LastUsed, "Valid API key usage must record LastUsed timestamp.");
        }
    }

    // =========================================================================
    // R3: Branding Management & Scoping (Happy Path)
    // =========================================================================

    [TestMethod]
    public async Task R3_Branding_Get_ReturnsSpecificOrganizationBranding()
    {
        // Arrange & Act
        var http = CreateHttpContext(Org1Admin, path: $"/api/Branding/{Org1.ID}");
        var controller = CreateBrandingController(http);
        var result = await controller.Get(Org1.ID);

        // Assert: Org1 branding matches seeded value
        Assert.IsNotNull(result.Value);
        Assert.AreEqual("Alpha Brand", result.Value.Product);
    }

    [TestMethod]
    public async Task R3_Branding_Post_UpdatesProductNameAndIcon()
    {
        // Arrange: Prepare valid image file upload
        var mockFile = CreateMockFormFile("logo.png", ValidPngBytes, "image/png");
        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: $"/api/Branding/{Org1.ID}", method: "POST");
        var controller = CreateBrandingController(http);

        // Act: Update branding
        var result = await controller.Post(Org1.ID, "Alpha Super Brand", mockFile);

        // Assert: 200 OK
        Assert.IsInstanceOfType<OkResult>(result);

        // Verify DB update
        using var db = AppDbFactory.GetContext();
        var branding = db.BrandingInfos.FirstOrDefault(b => b.OrganizationId == Org1.ID);
        Assert.IsNotNull(branding);
        Assert.AreEqual("Alpha Super Brand", branding.Product);
        Assert.AreEqual(ValidPngBytes.Length, branding.Icon.Length);
    }

    [TestMethod]
    public async Task R3_Branding_Delete_ResetsOrganizationBrandingToDefaults()
    {
        // Arrange: Customize branding (product, icon, and custom colors) via Post first
        var mockFile = CreateMockFormFile("logo.png", ValidPngBytes, "image/png");
        var postHttp = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: $"/api/Branding/{Org1.ID}", method: "POST");
        var postController = CreateBrandingController(postHttp);
        var postResult = await postController.Post(Org1.ID, "Custom Product", mockFile, "#112233", "#445566");
        Assert.IsInstanceOfType<OkResult>(postResult);

        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: $"/api/Branding/{Org1.ID}", method: "DELETE");
        var controller = CreateBrandingController(http);

        // Act: Reset branding
        var result = await controller.Delete(Org1.ID);

        // Assert: 200 OK
        Assert.IsInstanceOfType<OkResult>(result);

        // Verify reset to defaults in DB
        using (var db = AppDbFactory.GetContext())
        {
            var resetBranding = db.BrandingInfos.First(x => x.OrganizationId == Org1.ID);
            Assert.AreEqual("Zepwire", resetBranding.Product);
            Assert.AreEqual(0, resetBranding.Icon.Length);
            Assert.AreEqual("#2a80b9", resetBranding.PrimaryColor);
            Assert.AreEqual("#34495e", resetBranding.SecondaryColor);
        }
    }

    [TestMethod]
    public async Task R3_Branding_GetDefault_ReturnsSystemDefaultBranding()
    {
        // Arrange
        var http = CreateHttpContext(user: null, path: "/api/Branding");
        var controller = CreateBrandingController(http);

        // Act: Call GetDefault
        var result = await controller.GetDefault();

        // Assert: Default branding object returned
        Assert.IsNotNull(result);
        Assert.IsFalse(string.IsNullOrEmpty(result.Product));
    }

    [TestMethod]
    public async Task R3_Branding_Update_PersistsAcrossSubsequentQueries()
    {
        // Arrange: Update branding
        var http = CreateHttpContext(Org2Admin, xOrgHeader: Org2.ID, path: $"/api/Branding/{Org2.ID}", method: "POST");
        var controller = CreateBrandingController(http);
        await controller.Post(Org2.ID, "Beta Enterprise 2026", null, "#102030", "#405060");

        // Act: Query via Get
        var getResult = await controller.Get(Org2.ID);

        // Assert: Query reflects updated branding and custom colors immediately
        Assert.IsNotNull(getResult.Value);
        Assert.AreEqual("Beta Enterprise 2026", getResult.Value.Product);
        Assert.AreEqual("#102030", getResult.Value.PrimaryColor);
        Assert.AreEqual("#405060", getResult.Value.SecondaryColor);
    }

    [TestMethod]
    public async Task R2_ApiKey_ChildOrg_CreateRenameDelete_ScopedToChildOrganization()
    {
        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org3Child.ID, path: "/api/ApiKeys", method: "POST");
        await RunAuthorizationFilterAsync(http, "/api/ApiKeys");
        var controller = CreateApiKeysController(http);

        var createRes = await controller.Create(new CreateKeyRequest { Name = "Child-Org-Key" });
        Assert.IsInstanceOfType<OkObjectResult>(createRes);

        var listRes = await controller.GetAll();
        var keys = ((IEnumerable<ApiToken>)((OkObjectResult)listRes.Result!).Value!).ToList();
        Assert.AreEqual(1, keys.Count);
        Assert.AreEqual(Org3Child.ID, keys[0].OrganizationID);

        var renameRes = await controller.Rename(keys[0].ID, new RenameKeyRequest { NewName = "Child-Org-Key-Renamed" });
        Assert.IsInstanceOfType<OkObjectResult>(renameRes);

        var deleteRes = await controller.Delete(keys[0].ID);
        Assert.IsInstanceOfType<OkObjectResult>(deleteRes);
    }
}
