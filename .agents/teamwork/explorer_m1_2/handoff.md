# Handoff Report: Milestone 1 Branding Scoping & Authorization Architecture

**Explorer**: `explorer_m1_2` (Milestone 1 Branding Scoping Explorer)  
**Date**: 2026-11-01  
**Target Files**:
- `Server/API/BrandingController.cs`
- `Server/Services/DataService.cs`
- `Server/Services/Domain/IOrganizationDataService.cs`
- `Tests/Server.Tests/BrandingControllerTests.cs` (New test suite recommendation)

---

## 1. Observation

### 1.1 Existing `BrandingController.cs`
File: `/Users/sam/Documents/zepwire/Server/API/BrandingController.cs` (103 lines)

1. **Anonymous GET Endpoints** (Lines 25–53):
   ```csharp
   [HttpGet("{organizationId}")]
   public async Task<ActionResult<BrandingInfo>> Get(string organizationId)
   {
       var result = await _dataService.GetBrandingInfo(organizationId);
       _logger.LogResult(result);
       if (!result.IsSuccess)
       {
           return NotFound();
       }
       return result.Value;
   }

   [HttpGet]
   public async Task<BrandingInfo> GetDefault()
   ```
   - Observations:
     - Endpoints have no `[Authorize]` or `[ServiceFilter(typeof(ApiAuthorizationFilter))]` attributes.
     - They are publicly accessible to allow anonymous web clients, login screens, and installer download portals to display organization branding and logos.

2. **Cross-Tenant IDOR on POST and DELETE** (Lines 55–101):
   ```csharp
   [HttpPost("{organizationId}")]
   [ServiceFilter(typeof(Zepwire.Server.Auth.ApiAuthorizationFilter))]
   [RequiresPermission("branding")]
   public async Task<IActionResult> Post(string organizationId, [FromForm] string productName, [FromForm] IFormFile? icon)
   {
       var safeOrgId = FileUploadSecurity.SanitizePathSegment(organizationId);
       byte[] iconBytes = Array.Empty<byte>();
       ...
       await _dataService.UpdateBrandingInfo(safeOrgId, productName, iconBytes);
       return Ok();
   }

   [HttpDelete("{organizationId}")]
   [ServiceFilter(typeof(Zepwire.Server.Auth.ApiAuthorizationFilter))]
   [RequiresPermission("branding")]
   public async Task<IActionResult> Delete(string organizationId)
   {
       var safeOrgId = FileUploadSecurity.SanitizePathSegment(organizationId);
       await _dataService.ResetBranding(safeOrgId);
       return Ok();
   }
   ```
   - Observations:
     - The filter `ApiAuthorizationFilter` verifies session authentication and confirms the user has permissions for the `"branding"` tab in their home organization.
     - The filter `[RequiresPermission("branding")]` checks if the caller's role grants `"branding"`.
     - **Vulnerability**: Neither filter checks whether the route parameter `{organizationId}` corresponds to the caller's organization. An authenticated administrator of Organization A who possesses the `"branding"` permission can submit `POST /api/Branding/{OrgB_ID}` or `DELETE /api/Branding/{OrgB_ID}` to modify or wipe Organization B's branding.
     - **Missing Color Support**: `Post` accepts only `[FromForm] string productName` and `[FromForm] IFormFile? icon`. It completely ignores `PrimaryColor` and `SecondaryColor`.

### 1.2 Existing `DataService.cs` & `IOrganizationDataService.cs`
File: `/Users/sam/Documents/zepwire/Server/Services/Domain/IOrganizationDataService.cs` (Line 31)
```csharp
Task UpdateBrandingInfo(string organizationId, string productName, byte[] iconBytes);
Task ResetBranding(string organizationId);
```
File: `/Users/sam/Documents/zepwire/Server/Services/DataService.cs` (Lines 2249–2275, 2077–2093)
```csharp
public async Task UpdateBrandingInfo(
    string organizationId,
    string productName,
    byte[] iconBytes)
{
    using var dbContext = _appDbFactory.GetContext();

    var organization = await dbContext.Organizations
        .Include(x => x.BrandingInfo)
        .FirstOrDefaultAsync(x => x.ID == organizationId);

    if (organization is null)
    {
        return;
    }

    organization.BrandingInfo ??= new BrandingInfo();

    organization.BrandingInfo.Product = productName;

    if (iconBytes?.Any() == true)
    {
        organization.BrandingInfo.Icon = iconBytes;
    }

    await dbContext.SaveChangesAsync();
}

public async Task ResetBranding(string organizationId)
{
    using var dbContext = _appDbFactory.GetContext();

    var organization = await dbContext.Organizations
       .Include(x => x.BrandingInfo)
       .FirstOrDefaultAsync(x => x.ID == organizationId);

    if (organization?.BrandingInfo is null)
    {
        return;
    }

    organization.BrandingInfo.Product = "Zepwire";
    organization.BrandingInfo.Icon = Array.Empty<byte>();
    await dbContext.SaveChangesAsync();
}
```
- Observations:
  - `UpdateBrandingInfo` only updates `Product` and `Icon`.
  - `ResetBranding` only resets `Product = "Zepwire"` and `Icon = []`.
  - Neither persists or resets `PrimaryColor` or `SecondaryColor`.

### 1.3 Existing `BrandingInfo` Entity
File: `/Users/sam/Documents/zepwire/Shared/Entities/BrandingInfo.cs` (Lines 8–31)
```csharp
public class BrandingInfo
{
    public static BrandingInfo Default => new();

    public byte[] Icon { get; set; } = [];

    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public string Id { get; set; } = null!;

    [JsonIgnore]
    public Organization? Organization { get; set; }

    public string OrganizationId { get; set; } = null!;

    [StringLength(25)]
    public string Product { get; set; } = "Zepwire";

    [StringLength(7)]
    public string PrimaryColor { get; set; } = "#2a80b9";

    [StringLength(7)]
    public string SecondaryColor { get; set; } = "#34495e";
}
```
- Observations:
  - `PrimaryColor` and `SecondaryColor` are already mapped database entity properties with `[StringLength(7)]` constraints and default values (`#2a80b9` and `#34495e`).
  - No database migration is required.

### 1.4 Existing Organization Admin Checking Patterns
1. In `Server/Auth/OrganizationAdminRequirementHandler.cs` (Lines 32–36):
   ```csharp
   var user = userResult.Value;
   var role = user.UserOptions?.Role ?? "";
   bool isAdmin = user.IsAdministrator || 
                  user.IsServerAdmin || 
                  role.Equals("System Administrator", StringComparison.OrdinalIgnoreCase) || 
                  role.Equals("IT Administrator", StringComparison.OrdinalIgnoreCase);
   ```
2. In `Server/API/SelfServiceAppsController.cs` (Lines 155–167) & `ApiAuthorizationFilter.cs` (Lines 83–86):
   ```csharp
   var isSameOrg = !string.IsNullOrEmpty(callerOrgId) && targetOrgId == callerOrgId;
   var isMspParent = targetOrg != null && targetOrg.ParentOrganizationId == callerOrgId;
   if (!isSameOrg && !isMspParent) return Forbid();
   ```

---

## 2. Logic Chain

1. **Authorization Gap & IDOR**:
   - `BrandingController` currently delegates authorization exclusively to `ApiAuthorizationFilter` and `[RequiresPermission("branding")]`.
   - While `[RequiresPermission("branding")]` verifies the user has the "branding" permission in the user's home organization, it does NOT inspect or validate the route parameter `{organizationId}`.
   - An administrator of Tenant A can issue `POST /api/Branding/{TenantB_Id}` or `DELETE /api/Branding/{TenantB_Id}` and successfully overwrite or erase Tenant B's branding (Insecure Direct Object Reference / IDOR).

2. **Tenant Boundary Enforcement**:
   - To eliminate IDOR, `BrandingController` must verify caller organization scope:
     `user.IsServerAdmin || user.OrganizationID == targetOrgId || isChildOrg`, where `isChildOrg = targetOrg.ParentOrganizationId == user.OrganizationID`.
   - If the caller is not an organization administrator (`!user.IsServerAdmin && !user.IsAdministrator && role != "System Administrator" && role != "IT Administrator"`), or if the caller does not have rights over `targetOrgId`, the action must return `403 Forbidden` (`Forbid()`).

3. **Color Configuration**:
   - `BrandingInfo` already contains `PrimaryColor` and `SecondaryColor`, but `POST` and `DataService.UpdateBrandingInfo` do not expose or persist them.
   - Adding `[FromForm] string? primaryColor = null` and `[FromForm] string? secondaryColor = null` with hex validation (`^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$`) allows full color configuration.
   - `ResetBranding` should also restore `PrimaryColor` to `"#2a80b9"` and `SecondaryColor` to `"#34495e"`.

4. **Public/Anonymous GET Availability**:
   - `GET /api/Branding/{organizationId}` and `GET /api/Branding` must remain without authorization attributes to allow unauthenticated display of branding assets on login screens and portals.

---

## 3. Caveats

1. **Unmapped Legacy DTO**:
   `BrandingConfig.cs` (`Shared/Entities/BrandingConfig.cs`) is not mapped in `AppDb.cs` and is unused by `Server`. Do NOT modify or depend on `BrandingConfig`. All database storage utilizes `BrandingInfo.cs`.
2. **Pre-existing Test Assertion**:
   In `Tests/Server.Tests/AgentHubTests.cs`, the test `DeviceCameOnline_MismatchedVerificationToken_RejectsRegistration` has a pre-existing assertion mismatch unrelated to branding. Tests should be filtered with `--filter "FullyQualifiedName!~AgentHubTests"`.
3. **Sandbox Sockets**:
   Running `dotnet test` directly in the macOS seatbelt sandbox may encounter connection timeouts due to socket loopback restrictions between `vstest.console` and `testhost`. Use `BypassSandbox: true` when executing tests in terminal commands.

---

## 4. Conclusion & Complete Implementation Plan for Worker

### 4.1 Plan Summary
1. Update `IOrganizationDataService.cs` to add optional `primaryColor` and `secondaryColor` parameters to `UpdateBrandingInfo`.
2. Update `DataService.cs` in `UpdateBrandingInfo` to persist `PrimaryColor` and `SecondaryColor`, and in `ResetBranding` to restore default colors (`#2a80b9` and `#34495e`). Also ensure orphan branding entries are properly attached.
3. Update `BrandingController.cs`:
   - Keep `GET` anonymous and functional.
   - Implement private helper `IsAuthorizedForOrganizationAsync(string targetOrgId)`.
   - In `Post` and `Delete`, call `if (!await IsAuthorizedForOrganizationAsync(safeOrgId)) return Forbid();`.
   - In `Post`, accept `[FromForm] string? primaryColor = null` and `[FromForm] string? secondaryColor = null`, sanitize and validate hex patterns, and pass to `_dataService.UpdateBrandingInfo`.
4. Create comprehensive unit tests in `Tests/Server.Tests/BrandingControllerTests.cs`.

---

### 4.2 Exact Before / After Code Recommendations

#### File 1: `Server/Services/Domain/IOrganizationDataService.cs`
**Line 31**:
```csharp
<<<< BEFORE
    Task UpdateBrandingInfo(string organizationId, string productName, byte[] iconBytes);
====
    Task UpdateBrandingInfo(string organizationId, string? productName, byte[]? iconBytes, string? primaryColor = null, string? secondaryColor = null);
>>>>
```

---

#### File 2: `Server/Services/DataService.cs`
**Lines 2077–2093 (`ResetBranding`)**:
```csharp
<<<< BEFORE
    public async Task ResetBranding(string organizationId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var organization = await dbContext.Organizations
           .Include(x => x.BrandingInfo)
           .FirstOrDefaultAsync(x => x.ID == organizationId);

        if (organization?.BrandingInfo is null)
        {
            return;
        }

        organization.BrandingInfo.Product = "Zepwire";
        organization.BrandingInfo.Icon = Array.Empty<byte>();
        await dbContext.SaveChangesAsync();
    }
====
    public async Task ResetBranding(string organizationId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var organization = await dbContext.Organizations
           .Include(x => x.BrandingInfo)
           .FirstOrDefaultAsync(x => x.ID == organizationId);

        if (organization?.BrandingInfo is null)
        {
            var existingBranding = await dbContext.BrandingInfos
                .FirstOrDefaultAsync(b => b.OrganizationId == organizationId);
            if (existingBranding != null)
            {
                existingBranding.Product = "Zepwire";
                existingBranding.Icon = Array.Empty<byte>();
                existingBranding.PrimaryColor = "#2a80b9";
                existingBranding.SecondaryColor = "#34495e";
                await dbContext.SaveChangesAsync();
            }
            return;
        }

        organization.BrandingInfo.Product = "Zepwire";
        organization.BrandingInfo.Icon = Array.Empty<byte>();
        organization.BrandingInfo.PrimaryColor = "#2a80b9";
        organization.BrandingInfo.SecondaryColor = "#34495e";
        await dbContext.SaveChangesAsync();
    }
>>>>
```

**Lines 2249–2275 (`UpdateBrandingInfo`)**:
```csharp
<<<< BEFORE
    public async Task UpdateBrandingInfo(
        string organizationId,
        string productName,
        byte[] iconBytes)
    {
        using var dbContext = _appDbFactory.GetContext();

        var organization = await dbContext.Organizations
            .Include(x => x.BrandingInfo)
            .FirstOrDefaultAsync(x => x.ID == organizationId);

        if (organization is null)
        {
            return;
        }

        organization.BrandingInfo ??= new BrandingInfo();

        organization.BrandingInfo.Product = productName;

        if (iconBytes?.Any() == true)
        {
            organization.BrandingInfo.Icon = iconBytes;
        }

        await dbContext.SaveChangesAsync();
    }
====
    public async Task UpdateBrandingInfo(
        string organizationId,
        string? productName,
        byte[]? iconBytes,
        string? primaryColor = null,
        string? secondaryColor = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var organization = await dbContext.Organizations
            .Include(x => x.BrandingInfo)
            .FirstOrDefaultAsync(x => x.ID == organizationId);

        if (organization is null)
        {
            return;
        }

        if (organization.BrandingInfo is null)
        {
            var existingBranding = await dbContext.BrandingInfos
                .FirstOrDefaultAsync(b => b.OrganizationId == organizationId);
            if (existingBranding != null)
            {
                organization.BrandingInfo = existingBranding;
            }
            else
            {
                organization.BrandingInfo = new BrandingInfo { OrganizationId = organizationId };
                dbContext.BrandingInfos.Add(organization.BrandingInfo);
            }
        }

        if (!string.IsNullOrWhiteSpace(productName))
        {
            organization.BrandingInfo.Product = productName;
        }

        if (iconBytes is not null && iconBytes.Length > 0)
        {
            organization.BrandingInfo.Icon = iconBytes;
        }

        if (!string.IsNullOrWhiteSpace(primaryColor))
        {
            organization.BrandingInfo.PrimaryColor = primaryColor;
        }

        if (!string.IsNullOrWhiteSpace(secondaryColor))
        {
            organization.BrandingInfo.SecondaryColor = secondaryColor;
        }

        await dbContext.SaveChangesAsync();
    }
>>>>
```

---

#### File 3: `Server/API/BrandingController.cs`
**Complete proposed replacement file content**:
```csharp
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Auth;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Extensions;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
public class BrandingController : ControllerBase
{
    private readonly IDataService _dataService;
    private readonly ILogger<BrandingController> _logger;

    public BrandingController(
        IDataService dataService,
        ILogger<BrandingController> logger)
    {
        _dataService = dataService;
        _logger = logger;
    }

    [HttpGet("{organizationId}")]
    public async Task<ActionResult<BrandingInfo>> Get(string organizationId)
    {
        var safeOrgId = FileUploadSecurity.SanitizePathSegment(organizationId);
        var result = await _dataService.GetBrandingInfo(safeOrgId);
        _logger.LogResult(result);
        if (!result.IsSuccess)
        {
            return NotFound();
        }
        return result.Value;
    }

    [HttpGet]
    public async Task<BrandingInfo> GetDefault()
    {
        var orgResult = await _dataService.GetDefaultOrganization();
        if (!orgResult.IsSuccess)
        {
            return new();
        }

        var brandingResult = await _dataService.GetBrandingInfo(orgResult.Value.ID);
        if (!brandingResult.IsSuccess || brandingResult.Value is null)
        {
            return new();
        }

        return brandingResult.Value;
    }

    [HttpPost("{organizationId}")]
    [ServiceFilter(typeof(Zepwire.Server.Auth.ApiAuthorizationFilter))]
    [RequiresPermission("branding")]
    public async Task<IActionResult> Post(
        string organizationId,
        [FromForm] string? productName,
        [FromForm] IFormFile? icon,
        [FromForm] string? primaryColor = null,
        [FromForm] string? secondaryColor = null)
    {
        var safeOrgId = FileUploadSecurity.SanitizePathSegment(organizationId);
        if (string.IsNullOrWhiteSpace(safeOrgId))
        {
            return BadRequest("Invalid organization ID.");
        }

        if (!await IsAuthorizedForOrganizationAsync(safeOrgId))
        {
            return Forbid();
        }

        if (productName is not null && productName.Length > 25)
        {
            return BadRequest("Product name must be 25 characters or fewer.");
        }

        if (!string.IsNullOrWhiteSpace(primaryColor))
        {
            primaryColor = primaryColor.Trim();
            if (!primaryColor.StartsWith("#") && (primaryColor.Length == 3 || primaryColor.Length == 6))
            {
                primaryColor = "#" + primaryColor;
            }
            if (primaryColor.Length > 7 || !Regex.IsMatch(primaryColor, @"^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$"))
            {
                return BadRequest("PrimaryColor must be a valid hex color code (e.g. #2a80b9).");
            }
        }

        if (!string.IsNullOrWhiteSpace(secondaryColor))
        {
            secondaryColor = secondaryColor.Trim();
            if (!secondaryColor.StartsWith("#") && (secondaryColor.Length == 3 || secondaryColor.Length == 6))
            {
                secondaryColor = "#" + secondaryColor;
            }
            if (secondaryColor.Length > 7 || !Regex.IsMatch(secondaryColor, @"^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$"))
            {
                return BadRequest("SecondaryColor must be a valid hex color code (e.g. #34495e).");
            }
        }

        byte[] iconBytes = Array.Empty<byte>();
        if (icon is not null)
        {
            if (icon.Length > 1_024_000)
            {
                return BadRequest("File size must be under 1 MB.");
            }

            var ext = Path.GetExtension(icon.FileName).ToLowerInvariant();
            var allowedImageExts = new[] { ".png", ".jpg", ".jpeg", ".ico", ".gif", ".webp" };
            if (!allowedImageExts.Contains(ext))
            {
                return BadRequest("Only PNG, JPEG, ICO, GIF, or WEBP images are allowed (SVG is not supported for security reasons).");
            }

            using (var checkStream = icon.OpenReadStream())
            {
                if (!FileUploadSecurity.ValidateImageSignature(checkStream, ext))
                {
                    return BadRequest("Uploaded file content does not match the image signature.");
                }
            }

            using var stream = new MemoryStream();
            await icon.CopyToAsync(stream);
            iconBytes = stream.ToArray();
        }

        await _dataService.UpdateBrandingInfo(safeOrgId, productName, iconBytes, primaryColor, secondaryColor);
        return Ok();
    }

    [HttpDelete("{organizationId}")]
    [ServiceFilter(typeof(Zepwire.Server.Auth.ApiAuthorizationFilter))]
    [RequiresPermission("branding")]
    public async Task<IActionResult> Delete(string organizationId)
    {
        var safeOrgId = FileUploadSecurity.SanitizePathSegment(organizationId);
        if (string.IsNullOrWhiteSpace(safeOrgId))
        {
            return BadRequest("Invalid organization ID.");
        }

        if (!await IsAuthorizedForOrganizationAsync(safeOrgId))
        {
            return Forbid();
        }

        await _dataService.ResetBranding(safeOrgId);
        return Ok();
    }

    private async Task<bool> IsAuthorizedForOrganizationAsync(string targetOrganizationId)
    {
        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(User.Identity.Name))
        {
            return false;
        }

        var userResult = await _dataService.GetUserByName(User.Identity.Name);
        if (!userResult.IsSuccess || userResult.Value is null)
        {
            return false;
        }

        var user = userResult.Value;
        var role = user.UserOptions?.Role ?? string.Empty;
        var isOrgAdmin = user.IsAdministrator ||
                         user.IsServerAdmin ||
                         role.Equals("System Administrator", StringComparison.OrdinalIgnoreCase) ||
                         role.Equals("IT Administrator", StringComparison.OrdinalIgnoreCase);

        if (!isOrgAdmin)
        {
            return false;
        }

        if (user.IsServerAdmin)
        {
            return true;
        }

        if (!string.IsNullOrEmpty(user.OrganizationID) && user.OrganizationID == targetOrganizationId)
        {
            return true;
        }

        if (!string.IsNullOrEmpty(user.OrganizationID))
        {
            var targetOrgResult = await _dataService.GetOrganizationById(targetOrganizationId);
            if (targetOrgResult.IsSuccess && targetOrgResult.Value is not null)
            {
                return targetOrgResult.Value.ParentOrganizationId == user.OrganizationID;
            }
        }

        return false;
    }
}
```

---

#### File 4: Proposed New Unit Test Suite (`Tests/Server.Tests/BrandingControllerTests.cs`)
```csharp
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Zepwire.Server.API;
using Zepwire.Server.Services;
using Zepwire.Shared;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Tests;

[TestClass]
public class BrandingControllerTests
{
    private Mock<IDataService> _mockDataService = null!;
    private Mock<ILogger<BrandingController>> _mockLogger = null!;
    private BrandingController _controller = null!;

    [TestInitialize]
    public void Setup()
    {
        _mockDataService = new Mock<IDataService>();
        _mockLogger = new Mock<ILogger<BrandingController>>();

        _controller = new BrandingController(
            _mockDataService.Object,
            _mockLogger.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    private void SetUser(string userName)
    {
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Name, userName)
        }, "mock");
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(identity);
    }

    [TestMethod]
    public async Task Get_Anonymous_ReturnsBranding()
    {
        var branding = new BrandingInfo
        {
            OrganizationId = "org-1",
            Product = "Acme Portal",
            PrimaryColor = "#ff0000",
            SecondaryColor = "#00ff00"
        };
        _mockDataService.Setup(s => s.GetBrandingInfo("org-1"))
            .ReturnsAsync(Result.Ok(branding));

        var result = await _controller.Get("org-1");

        Assert.IsNotNull(result);
        Assert.AreEqual(branding, result.Value);
    }

    [TestMethod]
    public async Task Post_CrossTenant_ReturnsForbid()
    {
        SetUser("admin@tenantA.com");
        var userA = new ZepwireUser
        {
            UserName = "admin@tenantA.com",
            OrganizationID = "tenant-a",
            IsAdministrator = true,
            IsServerAdmin = false
        };
        _mockDataService.Setup(s => s.GetUserByName("admin@tenantA.com"))
            .ReturnsAsync(Result.Ok(userA));
        _mockDataService.Setup(s => s.GetOrganizationById("tenant-b"))
            .ReturnsAsync(Result.Ok(new Organization { ID = "tenant-b", OrganizationName = "Tenant B", ParentOrganizationId = null }));

        var result = await _controller.Post("tenant-b", "Hacked Brand", null, "#112233", "#445566");

        Assert.IsInstanceOfType(result, typeof(ForbidResult));
    }

    [TestMethod]
    public async Task Post_NonAdminUser_ReturnsForbid()
    {
        SetUser("tech@tenantA.com");
        var techUser = new ZepwireUser
        {
            UserName = "tech@tenantA.com",
            OrganizationID = "tenant-a",
            IsAdministrator = false,
            IsServerAdmin = false,
            UserOptions = new ZepwireUserOptions { Role = "Support Technician" }
        };
        _mockDataService.Setup(s => s.GetUserByName("tech@tenantA.com"))
            .ReturnsAsync(Result.Ok(techUser));

        var result = await _controller.Post("tenant-a", "New Brand", null, null, null);

        Assert.IsInstanceOfType(result, typeof(ForbidResult));
    }

    [TestMethod]
    public async Task Post_AuthorizedTenantAdmin_UpdatesBrandingAndColors()
    {
        SetUser("admin@tenantA.com");
        var userA = new ZepwireUser
        {
            UserName = "admin@tenantA.com",
            OrganizationID = "tenant-a",
            IsAdministrator = true,
            IsServerAdmin = false
        };
        _mockDataService.Setup(s => s.GetUserByName("admin@tenantA.com"))
            .ReturnsAsync(Result.Ok(userA));
        _mockDataService.Setup(s => s.UpdateBrandingInfo("tenant-a", "Custom Brand", It.IsAny<byte[]>(), "#123456", "#654321"))
            .Returns(Task.CompletedTask);

        var result = await _controller.Post("tenant-a", "Custom Brand", null, "#123456", "#654321");

        Assert.IsInstanceOfType(result, typeof(OkResult));
        _mockDataService.Verify(s => s.UpdateBrandingInfo("tenant-a", "Custom Brand", It.IsAny<byte[]>(), "#123456", "#654321"), Times.Once);
    }

    [TestMethod]
    public async Task Post_MspAdmin_AuthorizedForChildTenant()
    {
        SetUser("msp@parent.com");
        var mspUser = new ZepwireUser
        {
            UserName = "msp@parent.com",
            OrganizationID = "parent-msp",
            IsAdministrator = true,
            IsServerAdmin = false
        };
        _mockDataService.Setup(s => s.GetUserByName("msp@parent.com"))
            .ReturnsAsync(Result.Ok(mspUser));
        _mockDataService.Setup(s => s.GetOrganizationById("child-client"))
            .ReturnsAsync(Result.Ok(new Organization
            {
                ID = "child-client",
                OrganizationName = "Child Client",
                ParentOrganizationId = "parent-msp"
            }));

        var result = await _controller.Post("child-client", "Client Brand", null, "#111111", "#222222");

        Assert.IsInstanceOfType(result, typeof(OkResult));
        _mockDataService.Verify(s => s.UpdateBrandingInfo("child-client", "Client Brand", It.IsAny<byte[]>(), "#111111", "#222222"), Times.Once);
    }

    [TestMethod]
    public async Task Post_InvalidColor_ReturnsBadRequest()
    {
        SetUser("admin@tenantA.com");
        var userA = new ZepwireUser
        {
            UserName = "admin@tenantA.com",
            OrganizationID = "tenant-a",
            IsAdministrator = true
        };
        _mockDataService.Setup(s => s.GetUserByName("admin@tenantA.com"))
            .ReturnsAsync(Result.Ok(userA));

        var result = await _controller.Post("tenant-a", "Brand", null, "invalid-color-code", null);

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
    }

    [TestMethod]
    public async Task Delete_CrossTenant_ReturnsForbid()
    {
        SetUser("admin@tenantA.com");
        var userA = new ZepwireUser
        {
            UserName = "admin@tenantA.com",
            OrganizationID = "tenant-a",
            IsAdministrator = true,
            IsServerAdmin = false
        };
        _mockDataService.Setup(s => s.GetUserByName("admin@tenantA.com"))
            .ReturnsAsync(Result.Ok(userA));
        _mockDataService.Setup(s => s.GetOrganizationById("tenant-b"))
            .ReturnsAsync(Result.Ok(new Organization { ID = "tenant-b", OrganizationName = "Tenant B", ParentOrganizationId = null }));

        var result = await _controller.Delete("tenant-b");

        Assert.IsInstanceOfType(result, typeof(ForbidResult));
    }

    [TestMethod]
    public async Task Delete_AuthorizedTenantAdmin_ResetsBranding()
    {
        SetUser("admin@tenantA.com");
        var userA = new ZepwireUser
        {
            UserName = "admin@tenantA.com",
            OrganizationID = "tenant-a",
            IsAdministrator = true
        };
        _mockDataService.Setup(s => s.GetUserByName("admin@tenantA.com"))
            .ReturnsAsync(Result.Ok(userA));
        _mockDataService.Setup(s => s.ResetBranding("tenant-a"))
            .Returns(Task.CompletedTask);

        var result = await _controller.Delete("tenant-a");

        Assert.IsInstanceOfType(result, typeof(OkResult));
        _mockDataService.Verify(s => s.ResetBranding("tenant-a"), Times.Once);
    }
}
```

---

## 5. Verification Method

### 5.1 Build Verification
Execute build commands with local package cache and CLI home overrides:
```bash
HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet build Server/Server.csproj --no-restore
HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet build Tests/Server.Tests/Server.Tests.csproj --no-restore
```

### 5.2 Test Execution
Run the unit test suite (using `BypassSandbox: true`):
```bash
HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet test Tests/Server.Tests/Server.Tests.csproj --filter "FullyQualifiedName~BrandingControllerTests" --no-restore
```
And verify no regressions across remaining server tests:
```bash
HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet test Tests/Server.Tests/Server.Tests.csproj --filter "FullyQualifiedName!~AgentHubTests" --no-restore
```

### 5.3 Invalidation Conditions
- A user without organization administrator rights is able to post or delete branding for any organization.
- An administrator of Organization A is able to modify or delete branding for Organization B (where B is not a child of A).
- Anonymous callers to `GET /api/Branding/{organizationId}` receive 401 or 403 instead of 200 OK.
- `PrimaryColor` or `SecondaryColor` sent in `POST /api/Branding/{organizationId}` are not returned on subsequent `GET`.
