using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Zepwire.Server.API;
using Zepwire.Shared.Entities;
using static Zepwire.Server.API.ApiKeysController;

namespace Zepwire.E2E.Tests;

[TestClass]
[TestCategory("Tier4")]
public class Tier4_RealWorldScenariosTests : E2ETestBase
{
    [TestMethod]
    public async Task T4_Workflow_MspAdmin_WhiteLabelsChildOrg_And_ProvisionsScopedApiKeys()
    {
        // Step 1: MSP Admin starts in primary Org1 workspace and configures white-label branding + API key
        var httpParent = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: "/api/ApiKeys", method: "POST");
        var filterParent = await RunAuthorizationFilterAsync(httpParent, "/api/ApiKeys");
        Assert.IsNull(filterParent);

        var parentBranding = CreateBrandingController(httpParent);
        var parentLogo = CreateMockFormFile("parent-logo.png", ValidPngBytes, "image/png");
        var parentBrandRes = await parentBranding.Post(Org1.ID, "Apex MSP Cloud", parentLogo, "#0284c7", "#0f172a");
        Assert.IsInstanceOfType<OkResult>(parentBrandRes);

        var parentApiKeys = CreateApiKeysController(httpParent);
        var parentKeyRes = (OkObjectResult)await parentApiKeys.Create(new CreateKeyRequest { Name = "Apex Parent RMM Key" });
        var parentSecret = GetAnonymousProperty(parentKeyRes.Value, "Secret");
        Assert.IsTrue(parentSecret.Length >= 32);

        // Step 2: MSP Admin switches active workspace to managed client Org3Child via X-OrganizationId
        var httpChild = CreateHttpContext(Org1Admin, xOrgHeader: Org3Child.ID, path: "/api/ApiKeys", method: "POST");
        var filterChild = await RunAuthorizationFilterAsync(httpChild, "/api/ApiKeys");
        Assert.IsNull(filterChild);
        Assert.AreEqual(Org3Child.ID, httpChild.Request.Headers["OrganizationID"].ToString());

        var childBranding = CreateBrandingController(httpChild);
        var childLogo = CreateMockFormFile("client-logo.png", ValidPngBytes, "image/png");
        var childBrandRes = await childBranding.Post(Org3Child.ID, "Contoso Managed IT", childLogo, "#10b981", "#1e293b");
        Assert.IsInstanceOfType<OkResult>(childBrandRes);

        var childApiKeys = CreateApiKeysController(httpChild);
        var childKeyRes = (OkObjectResult)await childApiKeys.Create(new CreateKeyRequest { Name = "Contoso Integration Key" });
        var childSecret = GetAnonymousProperty(childKeyRes.Value, "Secret");
        Assert.IsTrue(childSecret.Length >= 32);

        // Step 3: Verify each organization's branding and API keys remain strictly isolated
        var getParentBrand = (await parentBranding.Get(Org1.ID)).Value!;
        var getChildBrand = (await childBranding.Get(Org3Child.ID)).Value!;
        Assert.AreEqual("Apex MSP Cloud", getParentBrand.Product);
        Assert.AreEqual("#0284c7", getParentBrand.PrimaryColor);
        Assert.AreEqual("Contoso Managed IT", getChildBrand.Product);
        Assert.AreEqual("#10b981", getChildBrand.PrimaryColor);

        var parentKeysList = ((IEnumerable<ApiToken>)((OkObjectResult)(await parentApiKeys.GetAll()).Result!).Value!).ToList();
        var childKeysList = ((IEnumerable<ApiToken>)((OkObjectResult)(await childApiKeys.GetAll()).Result!).Value!).ToList();
        Assert.AreEqual(1, parentKeysList.Count);
        Assert.AreEqual("Apex Parent RMM Key", parentKeysList[0].Name);
        Assert.AreEqual(1, childKeysList.Count);
        Assert.AreEqual("Contoso Integration Key", childKeysList[0].Name);

        // Step 4: Rename and revoke Child key without affecting Parent key
        var childKeyId = childKeysList[0].ID;
        var renameRes = await childApiKeys.Rename(childKeyId, new RenameKeyRequest { NewName = "Contoso Prod Key" });
        Assert.IsInstanceOfType<OkObjectResult>(renameRes);

        var deleteRes = await childApiKeys.Delete(childKeyId);
        Assert.IsInstanceOfType<OkObjectResult>(deleteRes);

        var childKeysAfterDelete = ((IEnumerable<ApiToken>)((OkObjectResult)(await childApiKeys.GetAll()).Result!).Value!).ToList();
        var parentKeysAfterDelete = ((IEnumerable<ApiToken>)((OkObjectResult)(await parentApiKeys.GetAll()).Result!).Value!).ToList();
        Assert.AreEqual(0, childKeysAfterDelete.Count);
        Assert.AreEqual(1, parentKeysAfterDelete.Count);
    }

    [TestMethod]
    public async Task T4_SecurityRegression_TenantAdmin_CannotTamperForeignBranding_Or_ManageForeignApiKeys()
    {
        // Seed a key in Org2 by Org2Admin
        var httpOrg2 = CreateHttpContext(Org2Admin, xOrgHeader: Org2.ID, path: "/api/ApiKeys", method: "POST");
        await RunAuthorizationFilterAsync(httpOrg2, "/api/ApiKeys");
        var org2KeysCtrl = CreateApiKeysController(httpOrg2);
        await org2KeysCtrl.Create(new CreateKeyRequest { Name = "Org2-Protected-Key" });
        var org2Keys = ((IEnumerable<ApiToken>)((OkObjectResult)(await org2KeysCtrl.GetAll()).Result!).Value!).ToList();
        var org2KeyId = org2Keys[0].ID;

        // Org1Admin attempts to tamper with Org2 branding directly
        var httpOrg1Spoof = CreateHttpContext(Org1Admin, xOrgHeader: Org2.ID, path: $"/api/Branding/{Org2.ID}", method: "POST");
        var spoofBrandingCtrl = CreateBrandingController(httpOrg1Spoof);
        var brandAttack = await spoofBrandingCtrl.Post(Org2.ID, "Defaced Brand", null);
        Assert.IsInstanceOfType<ForbidResult>(brandAttack);

        var brandResetAttack = await spoofBrandingCtrl.Delete(Org2.ID);
        Assert.IsInstanceOfType<ForbidResult>(brandResetAttack);

        // Org1Admin attempts to delete or rename Org2's API key under Org1 context
        var httpOrg1Keys = CreateHttpContext(Org1Admin, xOrgHeader: Org1.ID, path: "/api/ApiKeys", method: "DELETE");
        await RunAuthorizationFilterAsync(httpOrg1Keys, "/api/ApiKeys");
        var org1KeysCtrl = CreateApiKeysController(httpOrg1Keys);

        var renameAttack = await org1KeysCtrl.Rename(org2KeyId, new RenameKeyRequest { NewName = "Hijacked" });
        Assert.IsInstanceOfType<BadRequestObjectResult>(renameAttack);

        var deleteAttack = await org1KeysCtrl.Delete(org2KeyId);
        Assert.IsInstanceOfType<BadRequestObjectResult>(deleteAttack);

        // Verify Org2's branding and API key remain completely intact
        var org2Branding = (await spoofBrandingCtrl.Get(Org2.ID)).Value!;
        Assert.AreEqual("Beta Brand", org2Branding.Product);

        var org2KeysStillIntact = ((IEnumerable<ApiToken>)((OkObjectResult)(await org2KeysCtrl.GetAll()).Result!).Value!).ToList();
        Assert.AreEqual(1, org2KeysStillIntact.Count);
        Assert.AreEqual("Org2-Protected-Key", org2KeysStillIntact[0].Name);
    }

    [TestMethod]
    public async Task T4_Scenario1_MspAdministratorMultiTenantOnboardingAndProvisioningFlow()
    {
        // MSP Admin configures parent organization branding + API key, then switches to child organization
        // and provisions isolated branding + API key.
        await T4_Workflow_MspAdmin_WhiteLabelsChildOrg_And_ProvisionsScopedApiKeys();
    }

    [TestMethod]
    public async Task T4_Scenario2_TenantAdministratorSelfServiceBrandingAndKeyRotationFlow()
    {
        // Step 1: Tenant Admin (Org2Admin) customizes branding with product name, icon, and colors
        var httpOrg2 = CreateHttpContext(Org2Admin, xOrgHeader: Org2.ID, path: $"/api/Branding/{Org2.ID}", method: "POST");
        Assert.IsNull(await RunAuthorizationFilterAsync(httpOrg2, $"/api/Branding/{Org2.ID}"));

        var brandingCtrl = CreateBrandingController(httpOrg2);
        var logo = CreateMockFormFile("org2-logo.png", ValidPngBytes, "image/png");
        var postBrand = await brandingCtrl.Post(Org2.ID, "Beta Self-Service Portal", logo, "#2563eb", "#1e40af");
        Assert.IsInstanceOfType<OkResult>(postBrand);

        // Step 2: Tenant Admin creates an initial API key, validates it, then rotates (creates new, renames, deletes old)
        var httpKeys = CreateHttpContext(Org2Admin, xOrgHeader: Org2.ID, path: "/api/ApiKeys", method: "POST");
        Assert.IsNull(await RunAuthorizationFilterAsync(httpKeys, "/api/ApiKeys"));
        var keysCtrl = CreateApiKeysController(httpKeys);

        var key1Res = (OkObjectResult)await keysCtrl.Create(new CreateKeyRequest { Name = "Legacy-Automation-Key" });
        var key1Secret = GetAnonymousProperty(key1Res.Value, "Secret");
        var keysAfterCreate1 = ((IEnumerable<ApiToken>)((OkObjectResult)(await keysCtrl.GetAll()).Result!).Value!).ToList();
        Assert.AreEqual(1, keysAfterCreate1.Count);
        var key1Id = keysAfterCreate1[0].ID;

        Assert.IsTrue(await DataService.ValidateApiKey(key1Id, key1Secret, "/api/devices", "127.0.0.1"));

        // Rotate: create replacement key, rename it, and revoke legacy key
        var key2Res = (OkObjectResult)await keysCtrl.Create(new CreateKeyRequest { Name = "NextGen-Key-Temp" });
        var key2Secret = GetAnonymousProperty(key2Res.Value, "Secret");
        var keysAfterCreate2 = ((IEnumerable<ApiToken>)((OkObjectResult)(await keysCtrl.GetAll()).Result!).Value!).ToList();
        var key2Id = keysAfterCreate2.First(k => k.Name == "NextGen-Key-Temp").ID;

        Assert.IsInstanceOfType<OkObjectResult>(await keysCtrl.Rename(key2Id, new RenameKeyRequest { NewName = "Production-Active-Key" }));
        Assert.IsInstanceOfType<OkObjectResult>(await keysCtrl.Delete(key1Id));

        // Step 3: Verify old key is invalid, new key is valid, and resetting branding does not affect active API key
        Assert.IsFalse(await DataService.ValidateApiKey(key1Id, key1Secret, "/api/devices", "127.0.0.1"));
        Assert.IsTrue(await DataService.ValidateApiKey(key2Id, key2Secret, "/api/devices", "127.0.0.1"));

        Assert.IsInstanceOfType<OkResult>(await brandingCtrl.Delete(Org2.ID));
        var resetBrand = (await brandingCtrl.Get(Org2.ID)).Value!;
        Assert.AreEqual("Zepwire", resetBrand.Product);

        var finalKeys = ((IEnumerable<ApiToken>)((OkObjectResult)(await keysCtrl.GetAll()).Result!).Value!).ToList();
        Assert.AreEqual(1, finalKeys.Count);
        Assert.AreEqual("Production-Active-Key", finalKeys[0].Name);
    }

    [TestMethod]
    public async Task T4_Scenario3_AdversarialTenantBreachAndPrivilegeEscalationDefenseFlow()
    {
        // Step 1: Non-admin technician in Org1 attempts privilege escalation to Branding and API Keys
        var techBrandingHttp = CreateHttpContext(Org1User, xOrgHeader: Org1.ID, path: $"/api/Branding/{Org1.ID}", method: "POST");
        var techBrandingFilter = await RunAuthorizationFilterAsync(techBrandingHttp, $"/api/Branding/{Org1.ID}");
        Assert.IsNotNull(techBrandingFilter);
        Assert.AreEqual(403, ((ContentResult)techBrandingFilter).StatusCode);

        var techBrandingCtrl = CreateBrandingController(techBrandingHttp);
        Assert.IsInstanceOfType<ForbidResult>(await techBrandingCtrl.Post(Org1.ID, "Tech Escalation", null));
        Assert.IsInstanceOfType<ForbidResult>(await techBrandingCtrl.Delete(Org1.ID));

        var techKeysHttp = CreateHttpContext(Org1User, xOrgHeader: Org1.ID, path: "/api/ApiKeys", method: "POST");
        var techKeysFilter = await RunAuthorizationFilterAsync(techKeysHttp, "/api/ApiKeys");
        Assert.IsNotNull(techKeysFilter);
        Assert.AreEqual(403, ((ContentResult)techKeysFilter).StatusCode);

        var techKeysCtrl = CreateApiKeysController(techKeysHttp);
        Assert.IsInstanceOfType<ForbidResult>((await techKeysCtrl.GetAll()).Result);
        Assert.IsInstanceOfType<ForbidResult>(await techKeysCtrl.Create(new CreateKeyRequest { Name = "Escalated-Key" }));

        // Step 2: Cross-tenant admin breach attempt from Org1Admin against Org2 is blocked
        await T4_SecurityRegression_TenantAdmin_CannotTamperForeignBranding_Or_ManageForeignApiKeys();
    }
}


