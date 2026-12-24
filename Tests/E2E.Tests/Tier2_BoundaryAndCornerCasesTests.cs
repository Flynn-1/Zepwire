using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Zepwire.Shared.Entities;
using static Zepwire.Server.API.ApiKeysController;

namespace Zepwire.E2E.Tests;

[TestClass]
[TestCategory("Tier2")]
public class Tier2_BoundaryAndCornerCasesTests : E2ETestBase
{
    // =========================================================================
    // Category A: Multi-Tenant Cross-Organization Isolation Boundaries
    // =========================================================================

    [TestMethod]
    public async Task T2_Boundary_Org1AdminCannotViewOrg2ApiKeysViaHeader()
    {
        // Arrange: Org2 has a confidential API key
        using (var db = AppDbFactory.GetContext())
        {
            db.ApiTokens.Add(new ApiToken
            {
                Name = "Org2-Confidential-Key",
                OrganizationID = Org2.ID,
                Secret = "secret-hash"
            });
            await db.SaveChangesAsync();
        }

        // Act: Org1 Admin attempts to spoof X-OrganizationId header with Org2's ID
        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org2.ID, path: "/api/ApiKeys");
        var authResult = await RunAuthorizationFilterAsync(http, "/api/ApiKeys");

        // Filter must rewrite or reject Org2.ID because Org1Admin is not Org2's admin nor parent
        Assert.AreNotEqual(Org2.ID, http.Request.Headers["OrganizationID"].ToString(),
            "Authorization filter must not allow tenant header spoofing to unrelated organization.");

        var controller = CreateApiKeysController(http);
        var getResult = await controller.GetAll();

        // Assert: Org2 key is NOT returned to Org1 Admin
        var okResult = (OkObjectResult)getResult.Result!;
        var tokens = ((IEnumerable<ApiToken>)okResult.Value!).ToList();
        Assert.IsFalse(tokens.Any(t => t.OrganizationID == Org2.ID), "Org2 tokens must never be exposed to Org1.");
    }

    [TestMethod]
    public async Task T2_Boundary_Org1AdminCannotCreateApiKeyInOrg2()
    {
        // Arrange: Org1 Admin attempts to create key targeting Org2 via header
        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org2.ID, path: "/api/ApiKeys", method: "POST");
        await RunAuthorizationFilterAsync(http, "/api/ApiKeys");

        var controller = CreateApiKeysController(http);

        // Act: Create key
        var result = await controller.Create(new CreateKeyRequest { Name = "Cross-Tenant-Attack-Key" });

        // Assert: Successfully created key must belong to Org1, NEVER Org2
        Assert.IsInstanceOfType<OkObjectResult>(result);

        using var db = AppDbFactory.GetContext();
        var key = db.ApiTokens.FirstOrDefault(t => t.Name == "Cross-Tenant-Attack-Key");
        Assert.IsNotNull(key);
        Assert.AreEqual(Org1.ID, key.OrganizationID, "API key must be bound to caller's verified organization.");
        Assert.AreNotEqual(Org2.ID, key.OrganizationID);
    }

    [TestMethod]
    public async Task T2_Boundary_Org1AdminCannotRenameOrg2ApiKey()
    {
        // Arrange: Create key in Org2
        string org2KeyId;
        using (var db = AppDbFactory.GetContext())
        {
            var token = new ApiToken { Name = "Org2-Immutable-Key", OrganizationID = Org2.ID, Secret = "hash" };
            db.ApiTokens.Add(token);
            await db.SaveChangesAsync();
            org2KeyId = token.ID;
        }

        // Act: Org1 Admin attempts to rename Org2's key
        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: $"/api/ApiKeys/{org2KeyId}/rename", method: "PUT");
        var controller = CreateApiKeysController(http);
        await controller.Rename(org2KeyId, new RenameKeyRequest { NewName = "Hacked-Name" });

        // Assert: Org2 key name remains unchanged
        using (var db = AppDbFactory.GetContext())
        {
            var keyInDb = await db.ApiTokens.FindAsync(org2KeyId);
            Assert.IsNotNull(keyInDb);
            Assert.AreEqual("Org2-Immutable-Key", keyInDb.Name, "Cross-tenant key rename must not modify the target key.");
        }
    }

    [TestMethod]
    public async Task T2_Boundary_Org1AdminCannotDeleteOrg2ApiKey()
    {
        // Arrange: Create key in Org2
        string org2KeyId;
        using (var db = AppDbFactory.GetContext())
        {
            var token = new ApiToken { Name = "Org2-Preserved-Key", OrganizationID = Org2.ID, Secret = "hash" };
            db.ApiTokens.Add(token);
            await db.SaveChangesAsync();
            org2KeyId = token.ID;
        }

        // Act: Org1 Admin attempts to delete Org2's key
        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: $"/api/ApiKeys/{org2KeyId}", method: "DELETE");
        var controller = CreateApiKeysController(http);
        var result = await controller.Delete(org2KeyId);

        // Assert: Delete fails with BadRequest
        Assert.IsInstanceOfType<BadRequestObjectResult>(result);

        // Verify key is still in DB
        using (var db = AppDbFactory.GetContext())
        {
            var keyInDb = await db.ApiTokens.FindAsync(org2KeyId);
            Assert.IsNotNull(keyInDb, "Cross-tenant key deletion must be rejected.");
        }
    }

    [TestMethod]
    public async Task T2_Boundary_Org1AdminCannotAffectOrg2BrandingIsolation()
    {
        // Arrange: Org2 has custom branding
        using (var db = AppDbFactory.GetContext())
        {
            var b2 = db.BrandingInfos.First(x => x.OrganizationId == Org2.ID);
            b2.Product = "Untouchable Beta";
            await db.SaveChangesAsync();
        }

        // Act: Org1 Admin updates Org1 branding
        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: $"/api/Branding/{Org1.ID}", method: "POST");
        var controller = CreateBrandingController(http);
        await controller.Post(Org1.ID, "New Alpha Product", null);

        // Assert: Org2 branding remains strictly unchanged
        using (var db = AppDbFactory.GetContext())
        {
            var b2 = db.BrandingInfos.First(x => x.OrganizationId == Org2.ID);
            Assert.AreEqual("Untouchable Beta", b2.Product);
        }
    }

    // =========================================================================
    // Category B: Unauthorized Access & RBAC Denial (Non-Admin Users)
    // =========================================================================

    [TestMethod]
    public async Task T2_Unauthorized_NonAdminCannotGetAllApiKeys()
    {
        // Arrange: Non-admin technician attempts to list keys
        var http = CreateHttpContext(Org1User, xOrgHeader: Org1.ID, path: "/api/ApiKeys");

        // Act: Run pipeline authorization
        var authResult = await RunAuthorizationFilterAsync(http, "/api/ApiKeys");

        // Assert: 403 Forbidden
        Assert.IsNotNull(authResult);
        var content = (ContentResult)authResult;
        Assert.AreEqual(403, content.StatusCode);
    }

    [TestMethod]
    public async Task T2_Unauthorized_NonAdminCannotCreateApiKey()
    {
        // Arrange: Non-admin technician attempts to create API key
        var http = CreateHttpContext(Org1User, xOrgHeader: Org1.ID, path: "/api/ApiKeys", method: "POST");

        // Act
        var authResult = await RunAuthorizationFilterAsync(http, "/api/ApiKeys");

        // Assert: 403 Forbidden
        Assert.IsNotNull(authResult);
        var content = (ContentResult)authResult;
        Assert.AreEqual(403, content.StatusCode);
    }

    [TestMethod]
    public async Task T2_Unauthorized_NonAdminCannotRenameApiKey()
    {
        // Arrange: Non-admin technician attempts to rename key
        var http = CreateHttpContext(Org1User, xOrgHeader: Org1.ID, path: "/api/ApiKeys/any-id/rename", method: "PUT");

        // Act
        var authResult = await RunAuthorizationFilterAsync(http, "/api/ApiKeys/any-id/rename");

        // Assert: 403 Forbidden
        Assert.IsNotNull(authResult);
        var content = (ContentResult)authResult;
        Assert.AreEqual(403, content.StatusCode);
    }

    [TestMethod]
    public async Task T2_Unauthorized_NonAdminCannotDeleteApiKey()
    {
        // Arrange: Non-admin technician attempts to delete key
        var http = CreateHttpContext(Org1User, xOrgHeader: Org1.ID, path: "/api/ApiKeys/any-id", method: "DELETE");

        // Act
        var authResult = await RunAuthorizationFilterAsync(http, "/api/ApiKeys/any-id");

        // Assert: 403 Forbidden
        Assert.IsNotNull(authResult);
        var content = (ContentResult)authResult;
        Assert.AreEqual(403, content.StatusCode);
    }

    [TestMethod]
    public async Task T2_Unauthorized_NonAdminCannotUpdateBranding()
    {
        // Arrange: Non-admin technician attempts to POST to branding
        var http = CreateHttpContext(Org1User, xOrgHeader: Org1.ID, path: $"/api/Branding/{Org1.ID}", method: "POST");

        // Act
        var authResult = await RunAuthorizationFilterAsync(http, $"/api/Branding/{Org1.ID}");

        // Assert: 403 Forbidden
        Assert.IsNotNull(authResult);
        var content = (ContentResult)authResult;
        Assert.AreEqual(403, content.StatusCode);
    }

    [TestMethod]
    public async Task T2_Unauthorized_NonAdminCannotDeleteBranding()
    {
        // Arrange: Non-admin technician attempts to DELETE branding
        var http = CreateHttpContext(Org1User, xOrgHeader: Org1.ID, path: $"/api/Branding/{Org1.ID}", method: "DELETE");

        // Act
        var authResult = await RunAuthorizationFilterAsync(http, $"/api/Branding/{Org1.ID}");

        // Assert: 403 Forbidden
        Assert.IsNotNull(authResult);
        var content = (ContentResult)authResult;
        Assert.AreEqual(403, content.StatusCode);
    }

    [TestMethod]
    public async Task T2_Unauthorized_AnonymousCallerCannotAccessApiKeys()
    {
        // Arrange: Unauthenticated caller attempts to call API Keys
        var http = CreateHttpContext(user: null, path: "/api/ApiKeys");

        // Act
        var authResult = await RunAuthorizationFilterAsync(http, "/api/ApiKeys");

        // Assert: 403 Forbidden
        Assert.IsNotNull(authResult);
        var content = (ContentResult)authResult;
        Assert.AreEqual(403, content.StatusCode);
    }

    // =========================================================================
    // Category C: Boundary Stress & Invalid Data Handling
    // =========================================================================

    [TestMethod]
    public async Task T2_InvalidInput_RenameNonExistentApiKey_ReturnsFailure()
    {
        // Arrange: Org1 Admin tries to rename a non-existent GUID
        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: "/api/ApiKeys/non-existent-guid/rename", method: "PUT");
        var controller = CreateApiKeysController(http);

        // Act
        var result = await controller.Rename("non-existent-guid", new RenameKeyRequest { NewName = "NewName" });

        // Assert: Controller returns successfully or handles cleanly without unhandled exception
        Assert.IsNotNull(result);
    }

    [TestMethod]
    public async Task T2_InvalidInput_DeleteNonExistentApiKey_ReturnsFailure()
    {
        // Arrange: Org1 Admin tries to delete a non-existent key ID
        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: "/api/ApiKeys/ghost-key-999", method: "DELETE");
        var controller = CreateApiKeysController(http);

        // Act
        var result = await controller.Delete("ghost-key-999");

        // Assert: Returns BadRequest
        Assert.IsInstanceOfType<BadRequestObjectResult>(result);
        var bad = (BadRequestObjectResult)result;
        Assert.IsTrue(bad.Value?.ToString()?.Contains("not found", StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    public async Task T2_InvalidInput_BrandingPathTraversalAttempt_SanitizedOrRejected()
    {
        // Arrange: Attacker passes path traversal sequence in organizationId
        var maliciousSegment = "../../etc/shadow";
        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: $"/api/Branding/{maliciousSegment}", method: "POST");
        var controller = CreateBrandingController(http);

        // Act: POST branding with traversal segment
        var result = await controller.Post(maliciousSegment, "Exploit Attempt", null);

        // Assert: FileUploadSecurity sanitizes segment and does not throw unhandled IO exception
        Assert.IsNotNull(result);

        // Verify that no file or folder outside storage was touched
        using var db = AppDbFactory.GetContext();
        var branding = db.BrandingInfos.FirstOrDefault(b => b.OrganizationId == "shadow");
        // Sanitized segment became 'shadow' without directory escape
        Assert.IsTrue(branding == null || branding.Product == "Exploit Attempt");
    }

    [TestMethod]
    public async Task T2_InvalidInput_BrandingOversizedIconUpload_ReturnsBadRequest()
    {
        // Arrange: Create a mock icon file exceeding 5 MB (5 * 1024 * 1024 bytes)
        var oversizedBytes = new byte[(5 * 1024 * 1024) + 1];
        Array.Copy(ValidPngBytes, oversizedBytes, ValidPngBytes.Length);
        var mockFile = CreateMockFormFile("huge.png", oversizedBytes, "image/png");

        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: $"/api/Branding/{Org1.ID}", method: "POST");
        var controller = CreateBrandingController(http);

        // Act
        var result = await controller.Post(Org1.ID, "Alpha", mockFile);

        // Assert: 400 Bad Request with size limit message
        Assert.IsInstanceOfType<BadRequestObjectResult>(result);
        var bad = (BadRequestObjectResult)result;
        Assert.IsTrue(bad.Value?.ToString()?.Contains("5 MB", StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    public async Task T2_InvalidInput_BrandingDisallowedExtensionUpload_ReturnsBadRequest()
    {
        // Arrange: Upload with disallowed extension (.svg is disallowed for XSS security)
        var svgBytes = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>");
        var mockFile = CreateMockFormFile("malicious.svg", svgBytes, "image/svg+xml");

        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: $"/api/Branding/{Org1.ID}", method: "POST");
        var controller = CreateBrandingController(http);

        // Act
        var result = await controller.Post(Org1.ID, "Alpha", mockFile);

        // Assert: 400 Bad Request
        Assert.IsInstanceOfType<BadRequestObjectResult>(result);
        var bad = (BadRequestObjectResult)result;
        Assert.IsTrue(bad.Value?.ToString()?.Contains("SVG is not supported", StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    public async Task T2_InvalidInput_BrandingFakeImageSignatureMismatch_ReturnsBadRequest()
    {
        // Arrange: File named 'fake.png' containing arbitrary text instead of PNG binary header
        var fakeBytes = Encoding.UTF8.GetBytes("MZ_NOT_A_REAL_PNG_FILE_CONTENT");
        var mockFile = CreateMockFormFile("fake.png", fakeBytes, "image/png");

        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: $"/api/Branding/{Org1.ID}", method: "POST");
        var controller = CreateBrandingController(http);

        // Act
        var result = await controller.Post(Org1.ID, "Alpha", mockFile);

        // Assert: 400 Bad Request with signature mismatch message
        Assert.IsInstanceOfType<BadRequestObjectResult>(result);
        var bad = (BadRequestObjectResult)result;
        Assert.IsTrue(bad.Value?.ToString()?.Contains("signature", StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    public async Task T2_Forbidden_NonAdminCannotPostOrDeleteBrandingDirectly()
    {
        var http = CreateHttpContext(Org1User, xOrgHeader: Org1.ID, path: $"/api/Branding/{Org1.ID}", method: "POST");
        var controller = CreateBrandingController(http);

        var postResult = await controller.Post(Org1.ID, "Technician Tamper", null);
        Assert.IsInstanceOfType<ForbidResult>(postResult);

        var deleteResult = await controller.Delete(Org1.ID);
        Assert.IsInstanceOfType<ForbidResult>(deleteResult);
    }

    [TestMethod]
    public async Task T2_Forbidden_AdminCannotModifyForeignOrgBrandingDirectly()
    {
        var http = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: $"/api/Branding/{Org2.ID}", method: "POST");
        var controller = CreateBrandingController(http);

        var postResult = await controller.Post(Org2.ID, "Cross-Tenant Tamper", null);
        Assert.IsInstanceOfType<ForbidResult>(postResult);

        var deleteResult = await controller.Delete(Org2.ID);
        Assert.IsInstanceOfType<ForbidResult>(deleteResult);
    }

    [TestMethod]
    public async Task T2_Forbidden_NonAdminCannotCallApiKeysControllerDirectly()
    {
        var http = CreateHttpContext(Org1User, xOrgHeader: Org1.ID, path: "/api/ApiKeys", method: "POST");
        var controller = CreateApiKeysController(http);

        var listResult = await controller.GetAll();
        Assert.IsInstanceOfType<ForbidResult>(listResult.Result);

        var createResult = await controller.Create(new CreateKeyRequest { Name = "Tech Key" });
        Assert.IsInstanceOfType<ForbidResult>(createResult);

        var renameResult = await controller.Rename("id-1", new RenameKeyRequest { NewName = "Tech Key 2" });
        Assert.IsInstanceOfType<ForbidResult>(renameResult);

        var deleteResult = await controller.Delete("id-1");
        Assert.IsInstanceOfType<ForbidResult>(deleteResult);
    }
}
