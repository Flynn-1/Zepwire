using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Zepwire.Server.Auth;
using Zepwire.Shared;
using Zepwire.Shared.Entities;
using static Zepwire.Server.API.ApiKeysController;

namespace Zepwire.E2E.Tests;

[TestClass]
[TestCategory("Tier3")]
public class Tier3_CrossFeatureCombinationsTests : E2ETestBase
{
    [TestMethod]
    public async Task T3_Pairwise_TenantSwitching_UpdatesApiKeyListingsImmediately()
    {
        // Arrange: Seed keys in Org1 and Org3Child (Org1 is parent of Org3Child)
        using (var db = AppDbFactory.GetContext())
        {
            db.ApiTokens.Add(new ApiToken { Name = "Org1-Key", OrganizationID = Org1.ID, Secret = "hash1" });
            db.ApiTokens.Add(new ApiToken { Name = "Org3Child-Key", OrganizationID = Org3Child.ID, Secret = "hash2" });
            await db.SaveChangesAsync();
        }

        // Act 1: Query as Org1Admin in Org1 context
        var httpOrg1 = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: "/api/ApiKeys");
        await RunAuthorizationFilterAsync(httpOrg1, "/api/ApiKeys");
        var controller1 = CreateApiKeysController(httpOrg1);
        var res1 = (OkObjectResult)(await controller1.GetAll()).Result!;
        var tokensOrg1 = ((IEnumerable<ApiToken>)res1.Value!).ToList();

        // Assert 1: Sees Org1 keys only
        Assert.AreEqual(1, tokensOrg1.Count);
        Assert.AreEqual("Org1-Key", tokensOrg1[0].Name);

        // Act 2: Switch context to Org3Child
        var httpOrg3 = CreateHttpContext(Org1Admin, xOrgHeader: Org3Child.ID, path: "/api/ApiKeys");
        await RunAuthorizationFilterAsync(httpOrg3, "/api/ApiKeys");
        var controller3 = CreateApiKeysController(httpOrg3);

        // Assert 2: Filter accepted Child Org switch
        Assert.AreEqual(Org3Child.ID, httpOrg3.Request.Headers["OrganizationID"].ToString());
        var res3 = (OkObjectResult)(await controller3.GetAll()).Result!;
        var tokensOrg3 = ((IEnumerable<ApiToken>)res3.Value!).ToList();

        // Assert 3: Listing reflects Org3Child keys immediately
        Assert.IsFalse(tokensOrg3.Any(t => t.Name == "Org1-Key"), "Child org view must not display parent keys.");
    }

    [TestMethod]
    public async Task T3_Pairwise_TenantSwitching_MaintainsIsolatedBrandingProfiles()
    {
        // Arrange: Both Org1 and Org2 have distinct brandings
        var httpOrg1 = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: $"/api/Branding/{Org1.ID}", method: "POST");
        var branding1 = CreateBrandingController(httpOrg1);
        await branding1.Post(Org1.ID, "Alpha Workspace Brand", null);

        // Act: Switch context to Org2 as Org2 Admin and update branding
        var httpOrg2 = CreateHttpContext(Org2Admin, xOrgHeader: Org2.ID, path: $"/api/Branding/{Org2.ID}", method: "POST");
        var branding2 = CreateBrandingController(httpOrg2);
        await branding2.Post(Org2.ID, "Beta Enterprise Brand", null);

        // Assert: Both tenants maintain distinct, isolated profiles
        var get1 = await branding1.Get(Org1.ID);
        var get2 = await branding2.Get(Org2.ID);

        Assert.AreEqual("Alpha Workspace Brand", get1.Value!.Product);
        Assert.AreEqual("Beta Enterprise Brand", get2.Value!.Product);
    }

    [TestMethod]
    public async Task T3_Pairwise_MspAdmin_SwitchesBetweenParentAndChildTenants()
    {
        // Arrange: Org1Admin is MSP Admin of Org1. Org3Child is a child org (ParentOrganizationId = Org1.ID).
        var httpChild = CreateHttpContext(Org1Admin, xOrgHeader: Org3Child.ID, path: "/api/OrganizationManagement");

        // Act: Run authorization filter for Child Org
        var authResult = await RunAuthorizationFilterAsync(httpChild, "/api/OrganizationManagement");

        // Assert: Filter permits the switch and sets OrganizationID header to Child Org
        Assert.IsNull(authResult, "MSP admin must be permitted to manage authorized child tenants.");
        Assert.AreEqual(Org3Child.ID, httpChild.Request.Headers["OrganizationID"].ToString());

        // Child branding update works under child context
        var brandingController = CreateBrandingController(httpChild);
        var postResult = await brandingController.Post(Org3Child.ID, "Child Custom Brand", null);
        Assert.IsInstanceOfType<OkResult>(postResult);

        using var db = AppDbFactory.GetContext();
        var childBranding = db.BrandingInfos.First(b => b.OrganizationId == Org3Child.ID);
        Assert.AreEqual("Child Custom Brand", childBranding.Product);
    }

    [TestMethod]
    public async Task T3_Pairwise_MspAdmin_BlockedFromUnauthorizedUnrelatedTenant()
    {
        // Arrange: Org1Admin attempts to switch context to Org4External (unrelated, not a child)
        var httpExternal = CreateHttpContext(Org1Admin, xOrgHeader: Org4External.ID, path: "/api/ApiKeys", method: "POST");

        // Act: Run authorization filter
        await RunAuthorizationFilterAsync(httpExternal, "/api/ApiKeys");

        // Assert: Header spoofing was thwarted — OrganizationID was rewritten to Org1
        Assert.AreNotEqual(Org4External.ID, httpExternal.Request.Headers["OrganizationID"].ToString());
        Assert.AreEqual(Org1.ID, httpExternal.Request.Headers["OrganizationID"].ToString());

        // Any key created belongs to Org1, never Org4External
        var controller = CreateApiKeysController(httpExternal);
        await controller.Create(new CreateKeyRequest { Name = "Isolated-MSP-Key" });

        using var db = AppDbFactory.GetContext();
        var key = db.ApiTokens.FirstOrDefault(t => t.Name == "Isolated-MSP-Key");
        Assert.IsNotNull(key);
        Assert.AreEqual(Org1.ID, key.OrganizationID);
        Assert.AreNotEqual(Org4External.ID, key.OrganizationID);
    }

    [TestMethod]
    public async Task T3_Pairwise_ApiKeyAuthentication_EnforcesScopedResourceAccess()
    {
        // Arrange: Provision API key for Org1
        var httpSetup = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: "/api/ApiKeys", method: "POST");
        var controller = CreateApiKeysController(httpSetup);
        var createResult = (OkObjectResult)await controller.Create(new CreateKeyRequest { Name = "Fleet-Device-Key" });
        string secret = GetAnonymousProperty(createResult.Value, "Secret");

        string keyId;
        using (var db = AppDbFactory.GetContext())
        {
            keyId = db.ApiTokens.First(k => k.Name == "Fleet-Device-Key").ID;
        }

        // Enable API login in settings
        var settings = await DataService.GetSettings();
        settings.AllowApiLogin = true;
        await DataService.SaveSettings(settings);

        // Act 1: Call devices endpoint using API key header
        var httpApi = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        httpApi.Request.Path = "/api/devices";
        httpApi.Request.Method = "GET";
        httpApi.Request.Headers[AppConstants.ApiKeyHeaderName] = $"{keyId}:{secret}";

        var authResult = await RunAuthorizationFilterAsync(httpApi, "/api/devices");

        // Assert 1: Authentication succeeds and scopes OrganizationID to Org1
        Assert.IsNull(authResult, "Valid API key must be authenticated for non-admin endpoints.");
        Assert.AreEqual(Org1.ID, httpApi.Request.Headers["OrganizationID"].ToString());

        // Act 2: Attempt to access administrative tab (e.g. branding or user management) using API key
        var httpAdminAttempt = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        httpAdminAttempt.Request.Path = "/api/branding";
        httpAdminAttempt.Request.Method = "GET";
        httpAdminAttempt.Request.Headers[AppConstants.ApiKeyHeaderName] = $"{keyId}:{secret}";

        var adminAuthResult = await RunAuthorizationFilterAsync(httpAdminAttempt, "/api/branding");

        // Assert 2: API keys are strictly forbidden from accessing administrative endpoints
        Assert.IsNotNull(adminAuthResult);
        var content = (ContentResult)adminAuthResult;
        Assert.AreEqual(403, content.StatusCode);
        Assert.IsTrue(content.Content?.Contains("cannot access administrative endpoints", StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    public async Task T3_Pairwise_MidSessionUserPermissionRevocation_ImmediatelyEnforced()
    {
        // Arrange: User begins with MSP Administrator role
        var httpInitial = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: "/api/ApiKeys", method: "POST");
        var initialAuth = await RunAuthorizationFilterAsync(httpInitial, "/api/ApiKeys");
        Assert.IsNull(initialAuth, "Admin user initially passes authorization.");

        // Act: Demote user in database to regular technician
        using (var db = AppDbFactory.GetContext())
        {
            var dbUser = db.Users.First(u => u.Id == Org1Admin.Id);
            dbUser.IsAdministrator = false;
            dbUser.UserOptions = new Zepwire.Shared.Models.ZepwireUserOptions { Role = "Support Technician" };
            await db.SaveChangesAsync();
        }
        Org1Admin.IsAdministrator = false;

        // Next request in session attempts another API key operation
        var httpSubsequent = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: "/api/ApiKeys", method: "POST");
        var subsequentAuth = await RunAuthorizationFilterAsync(httpSubsequent, "/api/ApiKeys");

        // Assert: Demotion is immediately enforced on next pipeline evaluation
        Assert.IsNotNull(subsequentAuth);
        var content = (ContentResult)subsequentAuth;
        Assert.AreEqual(403, content.StatusCode);
    }

    [TestMethod]
    public async Task T3_Pairwise_TenantSwitching_BrandingAndApiKeys_IsolatedAcrossParentAndChildOrg()
    {
        // Parent context (Org1)
        var httpParent = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: "/api/ApiKeys", method: "POST");
        await RunAuthorizationFilterAsync(httpParent, "/api/ApiKeys");
        var parentKeysCtrl = CreateApiKeysController(httpParent);
        var parentBrandingCtrl = CreateBrandingController(httpParent);

        await parentBrandingCtrl.Post(Org1.ID, "MSP Parent Brand", null, "#111111", "#222222");
        await parentKeysCtrl.Create(new CreateKeyRequest { Name = "MSP Parent Automation Key" });

        // Child context (Org3Child)
        var httpChild = CreateHttpContext(Org1Admin, xOrgHeader: Org3Child.ID, path: "/api/ApiKeys", method: "POST");
        await RunAuthorizationFilterAsync(httpChild, "/api/ApiKeys");
        var childKeysCtrl = CreateApiKeysController(httpChild);
        var childBrandingCtrl = CreateBrandingController(httpChild);

        await childBrandingCtrl.Post(Org3Child.ID, "MSP Child Brand", null, "#333333", "#444444");
        await childKeysCtrl.Create(new CreateKeyRequest { Name = "MSP Child Automation Key" });

        // Verify Branding isolation
        var bParent = (await parentBrandingCtrl.Get(Org1.ID)).Value!;
        var bChild = (await childBrandingCtrl.Get(Org3Child.ID)).Value!;
        Assert.AreEqual("MSP Parent Brand", bParent.Product);
        Assert.AreEqual("#111111", bParent.PrimaryColor);
        Assert.AreEqual("MSP Child Brand", bChild.Product);
        Assert.AreEqual("#333333", bChild.PrimaryColor);

        // Verify API Keys isolation
        var kParent = ((IEnumerable<ApiToken>)((OkObjectResult)(await parentKeysCtrl.GetAll()).Result!).Value!).ToList();
        var kChild = ((IEnumerable<ApiToken>)((OkObjectResult)(await childKeysCtrl.GetAll()).Result!).Value!).ToList();
        Assert.AreEqual(1, kParent.Count);
        Assert.AreEqual("MSP Parent Automation Key", kParent[0].Name);
        Assert.AreEqual(1, kChild.Count);
        Assert.AreEqual("MSP Child Automation Key", kChild[0].Name);
    }

    [TestMethod]
    public async Task T3_Pairwise_MspAdmin_CanCreateRenameAndDeleteApiKeyInChildOrganization()
    {
        var httpParent = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: "/api/ApiKeys", method: "POST");
        await RunAuthorizationFilterAsync(httpParent, "/api/ApiKeys");
        var parentCtrl = CreateApiKeysController(httpParent);
        await parentCtrl.Create(new CreateKeyRequest { Name = "Parent-Untouched-Key" });

        var httpChild = CreateHttpContext(Org1Admin, xOrgHeader: Org3Child.ID, path: "/api/ApiKeys", method: "POST");
        await RunAuthorizationFilterAsync(httpChild, "/api/ApiKeys");
        var childCtrl = CreateApiKeysController(httpChild);

        var createRes = await childCtrl.Create(new CreateKeyRequest { Name = "Child-Lifecycle-Key" });
        Assert.IsInstanceOfType<OkObjectResult>(createRes);

        var childKeys = ((IEnumerable<ApiToken>)((OkObjectResult)(await childCtrl.GetAll()).Result!).Value!).ToList();
        Assert.AreEqual(1, childKeys.Count);
        var childKeyId = childKeys[0].ID;

        var renameRes = await childCtrl.Rename(childKeyId, new RenameKeyRequest { NewName = "Child-Renamed-Key" });
        Assert.IsInstanceOfType<OkObjectResult>(renameRes);

        var renamedKeys = ((IEnumerable<ApiToken>)((OkObjectResult)(await childCtrl.GetAll()).Result!).Value!).ToList();
        Assert.AreEqual("Child-Renamed-Key", renamedKeys[0].Name);

        var deleteRes = await childCtrl.Delete(childKeyId);
        Assert.IsInstanceOfType<OkObjectResult>(deleteRes);

        var remainingChildKeys = ((IEnumerable<ApiToken>)((OkObjectResult)(await childCtrl.GetAll()).Result!).Value!).ToList();
        Assert.AreEqual(0, remainingChildKeys.Count);

        var parentKeys = ((IEnumerable<ApiToken>)((OkObjectResult)(await parentCtrl.GetAll()).Result!).Value!).ToList();
        Assert.AreEqual(1, parentKeys.Count);
        Assert.AreEqual("Parent-Untouched-Key", parentKeys[0].Name);
    }

    [TestMethod]
    public async Task T3_Pairwise_MspAdmin_CanResetChildOrganizationBranding()
    {
        var httpParent = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: $"/api/Branding/{Org1.ID}", method: "POST");
        await RunAuthorizationFilterAsync(httpParent, $"/api/Branding/{Org1.ID}");
        var parentBrandingCtrl = CreateBrandingController(httpParent);
        await parentBrandingCtrl.Post(Org1.ID, "Parent Intact Brand", null, "#102030", "#405060");

        var httpChild = CreateHttpContext(Org1Admin, xOrgHeader: Org3Child.ID, path: $"/api/Branding/{Org3Child.ID}", method: "POST");
        await RunAuthorizationFilterAsync(httpChild, $"/api/Branding/{Org3Child.ID}");
        var childBrandingCtrl = CreateBrandingController(httpChild);

        var postChild = await childBrandingCtrl.Post(Org3Child.ID, "Custom Child Brand", null, "#abcdef", "#fedcba");
        Assert.IsInstanceOfType<OkResult>(postChild);

        var resetChild = await childBrandingCtrl.Delete(Org3Child.ID);
        Assert.IsInstanceOfType<OkResult>(resetChild);

        var childAfterReset = (await childBrandingCtrl.Get(Org3Child.ID)).Value!;
        Assert.AreEqual("Zepwire", childAfterReset.Product);

        var parentAfterChildReset = (await parentBrandingCtrl.Get(Org1.ID)).Value!;
        Assert.AreEqual("Parent Intact Brand", parentAfterChildReset.Product);
        Assert.AreEqual("#102030", parentAfterChildReset.PrimaryColor);
    }
}
