# Milestone 1 Handoff Report: API Key Organization Scoping & Isolation

**Explorer**: `explorer_m1_1`  
**Date**: 2026-11-01  
**Target Milestone**: Milestone 1 (Backend Scoping & Access Control)  
**Target Files**:
- `Server/API/ApiKeysController.cs`
- `Server/Services/Domain/IUserDataService.cs`
- `Server/Services/DataService.cs`
- `Tests/Server.Tests/ApiKeysControllerTests.cs` (New)
- `Tests/Server.Tests/DataServiceTests.cs`

---

## 1. Observation

### 1.1 Existing `ApiKeysController.cs` Scoping Deficiencies
Direct inspection of `Server/API/ApiKeysController.cs` (lines 24-91) revealed:
- **Line 34 (`GetAll`)**: Calls `_dataService.GetAllApiTokens(userResult.Value.Id)`. This queries solely by `user.OrganizationID`, ignoring any client-transmitted `X-OrganizationId` or `OrganizationId` headers.
- **Line 51 (`Create`)**: Calls `_dataService.CreateApiToken(userResult.Value.UserName ?? "", request.Name, secretHash)`. Tokens are hardcoded to `user.OrganizationID`.
- **Line 70 (`Rename`)**: Calls `_dataService.RenameApiToken(userResult.Value.UserName ?? "", keyId, request.NewName)`. Scoped exclusively to `user.OrganizationID`.
- **Line 84 (`Delete`)**: Calls `_dataService.DeleteApiToken(userResult.Value.UserName ?? "", keyId)`. Scoped exclusively to `user.OrganizationID`.
- **Lack of Authorization Checks**: None of the actions check whether `user.IsAdministrator` or `user.IsServerAdmin`. While action filters specify `[RequiresPermission("api-keys:...")]`, regular non-administrative users with that permission can view and manage API keys, directly violating Requirement R3 ("Non-administrative users or users without permission cannot view or modify organization branding or API keys").
- **Missing Header Resolution**: `Request.Headers.TryGetOrganizationId(out var orgId)` is never invoked. MSP administrators or Server Administrators cannot manage API keys for child organizations.

### 1.2 Existing `DataService.cs` API Token Methods
Direct inspection of `Server/Services/DataService.cs` revealed:
- **Lines 1121-1137 (`GetAllApiTokens`)**: Looks up user record by `userId`, then filters `dbContext.ApiTokens.Where(x => x.OrganizationID == user.OrganizationID)`.
- **Lines 666-686 (`CreateApiToken`)**: Looks up user record by `userName`, assigns `newToken.OrganizationID = user.OrganizationID`.
- **Lines 2053-2075 (`RenameApiToken`)**: Filters `dbContext.ApiTokens.FirstOrDefaultAsync(x => x.OrganizationID == user.OrganizationID && x.ID == tokenId)`.
- **Lines 780-803 (`DeleteApiToken`)**: Filters `dbContext.ApiTokens.FirstOrDefault(x => x.OrganizationID == user.OrganizationID && x.ID == tokenId)`.
- **Data Model Relational Links**: `ApiToken` (`Shared/Entities/ApiToken.cs`, line 80) already defines `public string OrganizationID { get; set; } = null!;`, and `Organization` (`Shared/Entities/Organization.cs`, line 92) defines `public ICollection<ApiToken> ApiTokens { get; set; } = [];`. `AppDb.cs` (line 118) configures `builder.Entity<Organization>().HasMany(x => x.ApiTokens).WithOne(x => x.Organization)`. No schema changes are needed.

### 1.3 Multi-Tenant Header Extraction and Authorization Infrastructure
Direct inspection of `Server/Extensions/IHeaderDictionaryExtensions.cs` and `Server/Auth/ApiAuthorizationFilter.cs` revealed:
- `IHeaderDictionaryExtensions.TryGetOrganizationId(this IHeaderDictionary headers, out string? organizationId)` checks `OrganizationId`, `OrganizationID`, and `X-OrganizationId` in order.
- `ApiAuthorizationFilter` establishes `Request.Headers["OrganizationID"]` and `Request.Headers["OrganizationId"]` for authenticated requests based on caller administrative roles and relationships (lines 54-100).
- `IDataService.GetOrganizationById(string organizationId)` (`Server/Services/Domain/IOrganizationDataService.cs`, line 23) returns `Result<Organization>`, where `Organization` has `ParentOrganizationId` (`Shared/Entities/Organization.cs`, line 103).

### 1.4 Baseline Build & Test Execution
- **Server Build**: Command `HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet build Server/Server.csproj --no-restore` succeeded with **0 warnings, 0 errors**.
- **Existing Test Suites**: `Tests/Shared.Tests` passed 8/8 tests (100%). In `Tests/Server.Tests`, 47/47 non-hub tests passed. Currently, there are no tests targeting `ApiKeysController`.

---

## 2. Logic Chain

1. **Header Scoping Resolution**:
   - `ApiKeysController` must inspect incoming headers via `Request.Headers.TryGetOrganizationId(out var orgId)` (from `Zepwire.Server.Extensions`).
   - If `orgId` is empty or not provided, it must safely fall back to `user.OrganizationID` for backward compatibility.
   - For `POST` creation requests, the request body `CreateKeyRequest` can optionally specify `OrganizationId`, which is evaluated if header extraction yields nothing.

2. **Caller Authorization Enforcement**:
   - Per Requirement R3 and Acceptance Criteria, API key management is strictly restricted to organization administrators and server administrators. Non-administrative users must receive HTTP 403 Forbidden.
   - Helper `IsAuthorizedForOrg(ZepwireUser user, string orgId)` validates:
     - If `user.IsServerAdmin == true`: Authorized (can manage any tenant).
     - If `user.IsAdministrator == false`: Unauthorized -> Returns `false` -> Controller returns HTTP 403 (`StatusCode(StatusCodes.Status403Forbidden, ...)`).
     - If `user.IsAdministrator == true` and `string.Equals(user.OrganizationID, orgId, StringComparison.OrdinalIgnoreCase)`: Authorized (admin managing own tenant).
     - If `user.IsAdministrator == true` and `user.OrganizationID != orgId`: Checks `await _dataService.GetOrganizationById(orgId)`. If the target organization's `ParentOrganizationId` matches `user.OrganizationID`, the caller is an MSP administrator managing a child client tenant -> Authorized.
     - Otherwise: Unauthorized cross-tenant access attempt -> Returns `false` -> Controller returns HTTP 403.

3. **DataService Organization-Scoped Overloads**:
   - Add 4 organization-scoped operations to `DataService`:
     - `GetApiTokensForOrganization(string orgId)`
     - `CreateApiTokenForOrganization(string orgId, string creatorName, string keyName, string secretHash)`
     - `RenameApiTokenForOrganization(string orgId, string keyId, string newName)`
     - `DeleteApiTokenForOrganization(string orgId, string keyId)`
   - Retain the existing user-based signatures (`GetAllApiTokens`, `CreateApiToken`, `RenameApiToken`, `DeleteApiToken`) as overloads that delegate to the organization-scoped methods. This eliminates breaking changes.
   - Update `IDataService` (`Server/Services/DataService.cs`) and `IUserDataService` (`Server/Services/Domain/IUserDataService.cs`) to declare the new methods.

4. **Multi-Tenant Scoping & Isolation Proof**:
   - **Retrieval Isolation**: `GetApiTokensForOrganization` queries `dbContext.ApiTokens.Where(x => x.OrganizationID == orgId)`. Keys created for Org A are never returned when querying Org B.
   - **Modification/Deletion Isolation**: `RenameApiTokenForOrganization` and `DeleteApiTokenForOrganization` search by `x.OrganizationID == orgId && x.ID == keyId`. Attempting to rename or delete an Org A token while scoped to Org B returns `Result.Fail("API token not found.")` / `NotFound`.
   - **Boundary Defense**: If an administrator of Org A attempts to supply Org B's ID in `X-OrganizationId`, `IsAuthorizedForOrg` halts execution immediately with HTTP 403 Forbidden before reaching `DataService`.
   - **Token Usage Isolation**: When an API token is used to authenticate requests (`ApiAuthorizationFilter.cs`, line 205), `http.Request.Headers["OrganizationID"]` is forced to `apiToken.OrganizationID`. Any operations performed with an Org A API token cannot operate on Org B data.

---

## 3. Caveats

1. **`ApiAuthorizationFilter` Casing & Inbound API Key Header Overwrite**:
   - When an external caller uses `X-Api-Key`, `ApiAuthorizationFilter.cs` line 205 sets `http.Request.Headers["OrganizationID"] = apiToken.OrganizationID;`.
   - It is strongly recommended that the Worker also set `http.Request.Headers["OrganizationId"] = apiToken.OrganizationID;` and `http.Request.Headers["X-OrganizationId"] = apiToken.OrganizationID;` at line 205 to prevent spoofed `X-OrganizationId` headers from persisting on incoming API key requests.
2. **`ZepwireUserOptions.Role` vs `IsAdministrator`**:
   - In some controllers, roles like `"Support Technician"` or `"Viewer"` may appear in `UserOptions.Role`. However, the security anchor for tenant administration across Zepwire is `user.IsAdministrator` and `user.IsServerAdmin`. Checking these booleans directly guarantees that privilege escalation via custom role strings is impossible.
3. **No Database Migration Required**:
   - The database schema in `AppDb` already has foreign keys, indexes, and navigation properties between `Organization` and `ApiToken`. No EF Core migrations are required.

---

## 4. Conclusion & Implementation Plan for Worker

### 4.1 Target File 1: `Server/Services/Domain/IUserDataService.cs`

#### Action: Add 4 new organization-scoped method declarations to the interface.

**Diff / Code to Add (insert around line 38):**
```csharp
    // Organization-scoped API token operations (Milestone 1)
    ApiToken[] GetApiTokensForOrganization(string orgId);
    Task<Result<ApiToken>> CreateApiTokenForOrganization(string orgId, string creatorName, string keyName, string secretHash);
    Task<Result> RenameApiTokenForOrganization(string orgId, string keyId, string newName);
    Task<Result> DeleteApiTokenForOrganization(string orgId, string keyId);
```

---

### 4.2 Target File 2: `Server/Services/DataService.cs`

#### A. Add declarations to `IDataService` interface (around lines 31-39):
```csharp
public interface IDataService :
    IDeviceDataService,
    IUserDataService,
    IAlertDataService,
    IScriptDataService,
    IOrganizationDataService
{
    // Organization-scoped API token operations
    ApiToken[] GetApiTokensForOrganization(string orgId);
    Task<Result<ApiToken>> CreateApiTokenForOrganization(string orgId, string creatorName, string keyName, string secretHash);
    Task<Result> RenameApiTokenForOrganization(string orgId, string keyId, string newName);
    Task<Result> DeleteApiTokenForOrganization(string orgId, string keyId);

    Task<string> AddSharedFile(IBrowserFile file, string organizationId, Action<double, string> progressCallback);
    Task<string> AddSharedFile(IFormFile file, string organizationId);
    Task<byte[]?> GetSharedFileContents(string fileId);
    Task<Result<SharedFile>> GetSharedFiled(string fileId);
    Task CleanupOldRecords();
    Task<SettingsModel> GetSettings();
    Task SaveSettings(SettingsModel settings);
}
```

#### B. Update `CreateApiToken` and add `CreateApiTokenForOrganization` (lines 666-686):

**Before:**
```csharp
    public async Task<Result<ApiToken>> CreateApiToken(string userName, string tokenName, string secretHash)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = dbContext.Users.FirstOrDefault(x => x.UserName == userName);

        if (user is null)
        {
            return Result.Fail<ApiToken>("User not found.");
        }
        
        var newToken = new ApiToken()
        {
            Name = tokenName,
            OrganizationID = user.OrganizationID,
            Secret = secretHash
        };
        dbContext.ApiTokens.Add(newToken);
        await dbContext.SaveChangesAsync();
        return Result.Ok(newToken);
    }
```

**After:**
```csharp
    public async Task<Result<ApiToken>> CreateApiToken(string userName, string tokenName, string secretHash)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = await dbContext.Users.FirstOrDefaultAsync(x => x.UserName == userName);
        if (user is null)
        {
            return Result.Fail<ApiToken>("User not found.");
        }

        return await CreateApiTokenForOrganization(user.OrganizationID, userName, tokenName, secretHash);
    }

    public async Task<Result<ApiToken>> CreateApiTokenForOrganization(
        string orgId,
        string creatorName,
        string keyName,
        string secretHash)
    {
        if (string.IsNullOrWhiteSpace(orgId))
        {
            return Result.Fail<ApiToken>("Organization ID cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(keyName))
        {
            return Result.Fail<ApiToken>("Key name cannot be empty.");
        }

        using var dbContext = _appDbFactory.GetContext();

        var orgExists = await dbContext.Organizations.AnyAsync(x => x.ID == orgId);
        if (!orgExists)
        {
            return Result.Fail<ApiToken>("Organization not found.");
        }

        var newToken = new ApiToken
        {
            Name = keyName,
            OrganizationID = orgId,
            Secret = secretHash,
            Scope = ApiTokenScope.FullAccess
        };

        dbContext.ApiTokens.Add(newToken);
        await dbContext.SaveChangesAsync();

        _logger.LogInformation("API token {KeyName} created for organization {OrgId} by {CreatorName}.", keyName, orgId, creatorName);

        return Result.Ok(newToken);
    }
```

#### C. Update `DeleteApiToken` and add `DeleteApiTokenForOrganization` (lines 780-803):

**Before:**
```csharp
    public async Task<Result> DeleteApiToken(string userName, string tokenId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = dbContext.Users.FirstOrDefault(x => x.UserName == userName);

        if (user is null)
        {
            return Result.Fail("User not found.");
        }

        var token = dbContext.ApiTokens.FirstOrDefault(x =>
            x.OrganizationID == user.OrganizationID &&
            x.ID == tokenId);

        if (token is null)
        {
            return Result.Fail("Token not found.");
        }

        dbContext.ApiTokens.Remove(token);
        await dbContext.SaveChangesAsync();
        return Result.Ok();
    }
```

**After:**
```csharp
    public async Task<Result> DeleteApiToken(string userName, string tokenId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = await dbContext.Users.FirstOrDefaultAsync(x => x.UserName == userName);
        if (user is null)
        {
            return Result.Fail("User not found.");
        }

        return await DeleteApiTokenForOrganization(user.OrganizationID, tokenId);
    }

    public async Task<Result> DeleteApiTokenForOrganization(string orgId, string keyId)
    {
        if (string.IsNullOrWhiteSpace(orgId) || string.IsNullOrWhiteSpace(keyId))
        {
            return Result.Fail("Organization ID and Key ID cannot be empty.");
        }

        using var dbContext = _appDbFactory.GetContext();

        var token = await dbContext.ApiTokens.FirstOrDefaultAsync(x =>
            x.OrganizationID == orgId &&
            x.ID == keyId);

        if (token is null)
        {
            return Result.Fail("Token not found.");
        }

        dbContext.ApiTokens.Remove(token);
        await dbContext.SaveChangesAsync();

        _logger.LogInformation("API token {KeyId} in organization {OrgId} deleted.", keyId, orgId);

        return Result.Ok();
    }
```

#### D. Update `GetAllApiTokens` and add `GetApiTokensForOrganization` (lines 1121-1137):

**Before:**
```csharp
    public ApiToken[] GetAllApiTokens(string userId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = dbContext.Users.FirstOrDefault(x => x.Id == userId);

        if (user is null)
        {
            return Array.Empty<ApiToken>();
        }

        return dbContext.ApiTokens
            .AsNoTracking()
            .Where(x => x.OrganizationID == user.OrganizationID)
            .OrderByDescending(x => x.LastUsed)
            .ToArray();
    }
```

**After:**
```csharp
    public ApiToken[] GetAllApiTokens(string userId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = dbContext.Users.FirstOrDefault(x => x.Id == userId);
        if (user is null || string.IsNullOrWhiteSpace(user.OrganizationID))
        {
            return Array.Empty<ApiToken>();
        }

        return GetApiTokensForOrganization(user.OrganizationID);
    }

    public ApiToken[] GetApiTokensForOrganization(string orgId)
    {
        if (string.IsNullOrWhiteSpace(orgId))
        {
            return Array.Empty<ApiToken>();
        }

        using var dbContext = _appDbFactory.GetContext();

        return dbContext.ApiTokens
            .AsNoTracking()
            .Where(x => x.OrganizationID == orgId)
            .OrderByDescending(x => x.LastUsed)
            .ToArray();
    }
```

#### E. Update `RenameApiToken` and add `RenameApiTokenForOrganization` (lines 2053-2075):

**Before:**
```csharp
    public async Task<Result> RenameApiToken(string userName, string tokenId, string tokenName)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = await dbContext.Users.FirstOrDefaultAsync(x => x.UserName == userName);
        if (user is null)
        {
            return Result.Fail("User not found.");
        }

        var token = await dbContext.ApiTokens.FirstOrDefaultAsync(x =>
            x.OrganizationID == user.OrganizationID &&
            x.ID == tokenId);

        if (token is null)
        {
            return Result.Fail("API token not found.");
        }

        token.Name = tokenName;
        await dbContext.SaveChangesAsync();
        return Result.Ok();
    }
```

**After:**
```csharp
    public async Task<Result> RenameApiToken(string userName, string tokenId, string tokenName)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = await dbContext.Users.FirstOrDefaultAsync(x => x.UserName == userName);
        if (user is null)
        {
            return Result.Fail("User not found.");
        }

        return await RenameApiTokenForOrganization(user.OrganizationID, tokenId, tokenName);
    }

    public async Task<Result> RenameApiTokenForOrganization(string orgId, string keyId, string newName)
    {
        if (string.IsNullOrWhiteSpace(orgId) || string.IsNullOrWhiteSpace(keyId))
        {
            return Result.Fail("Organization ID and Key ID cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(newName))
        {
            return Result.Fail("New key name cannot be empty.");
        }

        using var dbContext = _appDbFactory.GetContext();

        var token = await dbContext.ApiTokens.FirstOrDefaultAsync(x =>
            x.OrganizationID == orgId &&
            x.ID == keyId);

        if (token is null)
        {
            return Result.Fail("API token not found.");
        }

        token.Name = newName;
        await dbContext.SaveChangesAsync();

        _logger.LogInformation("API token {KeyId} in organization {OrgId} renamed to {NewName}.", keyId, orgId, newName);

        return Result.Ok();
    }
```

---

### 4.3 Target File 3: `Server/API/ApiKeysController.cs`

#### Action: Complete overhaul to enforce header-based organization extraction, administrative validation (403 Forbidden for non-admins and cross-tenant callers), and organization-scoped DataService operations.

**Before (Full File):**
```csharp
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Auth;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Helpers;

namespace Zepwire.Server.API;

[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ApiController]
[Route("api/[controller]")]
public class ApiKeysController : ControllerBase
{
    private readonly IDataService _dataService;
    private readonly ILogger<ApiKeysController> _logger;

    public ApiKeysController(IDataService dataService, ILogger<ApiKeysController> logger)
    {
        _dataService = dataService;
        _logger = logger;
    }

    [HttpGet]
    [RequiresPermission("api-keys:view")]
    public async Task<ActionResult<IEnumerable<ApiToken>>> GetAll()
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        var apiTokens = _dataService.GetAllApiTokens(userResult.Value.Id);
        return Ok(apiTokens);
    }

    [HttpPost]
    [RequiresPermission("api-keys:create")]
    public async Task<IActionResult> Create([FromBody] CreateKeyRequest request)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        var secret = RandomGenerator.GenerateString(48);
        var secretHash = new PasswordHasher<string>().HashPassword(string.Empty, secret);

        var result = await _dataService.CreateApiToken(userResult.Value.UserName ?? "", request.Name, secretHash);
        if (!result.IsSuccess)
        {
            return BadRequest(result.Reason);
        }

        return Ok(new { Secret = secret, Message = "Key created successfully." });
    }

    [HttpPut("{keyId}/rename")]
    [RequiresPermission("api-keys:view")]
    public async Task<IActionResult> Rename(string keyId, [FromBody] RenameKeyRequest request)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        await _dataService.RenameApiToken(userResult.Value.UserName ?? "", keyId, request.NewName);
        return Ok(new { Message = "Key renamed successfully." });
    }

    [HttpDelete("{keyId}")]
    [RequiresPermission("api-keys:delete")]
    public async Task<IActionResult> Delete(string keyId)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        var deleteResult = await _dataService.DeleteApiToken(userResult.Value.UserName ?? "", keyId);
        if (!deleteResult.IsSuccess)
        {
            return BadRequest(deleteResult.Reason);
        }

        return Ok(new { Message = "Key deleted successfully." });
    }

    public class CreateKeyRequest
    {
        public string Name { get; set; } = string.Empty;
    }

    public class RenameKeyRequest
    {
        public string NewName { get; set; } = string.Empty;
    }
}
```

**After (Full Replacement File):**
```csharp
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Auth;
using Zepwire.Server.Extensions;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Helpers;

namespace Zepwire.Server.API;

[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ApiController]
[Route("api/[controller]")]
public class ApiKeysController : ControllerBase
{
    private readonly IDataService _dataService;
    private readonly ILogger<ApiKeysController> _logger;

    public ApiKeysController(IDataService dataService, ILogger<ApiKeysController> logger)
    {
        _dataService = dataService;
        _logger = logger;
    }

    [HttpGet]
    [RequiresPermission("api-keys:view")]
    public async Task<ActionResult<IEnumerable<ApiToken>>> GetAll()
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        var orgId = ResolveTargetOrgId(user);

        if (!await IsAuthorizedForOrg(user, orgId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, "Caller is not authorized to view API keys for this organization.");
        }

        var apiTokens = _dataService.GetApiTokensForOrganization(orgId);
        return Ok(apiTokens);
    }

    [HttpPost]
    [RequiresPermission("api-keys:create")]
    public async Task<IActionResult> Create([FromBody] CreateKeyRequest request)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        var orgId = ResolveTargetOrgId(user, request?.OrganizationId);

        if (!await IsAuthorizedForOrg(user, orgId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, "Caller is not authorized to create API keys for this organization.");
        }

        if (string.IsNullOrWhiteSpace(request?.Name))
        {
            return BadRequest("Key name cannot be empty.");
        }

        var secret = RandomGenerator.GenerateString(48);
        var secretHash = new PasswordHasher<string>().HashPassword(string.Empty, secret);

        var result = await _dataService.CreateApiTokenForOrganization(
            orgId,
            user.UserName ?? string.Empty,
            request.Name,
            secretHash);

        if (!result.IsSuccess)
        {
            return BadRequest(result.Reason);
        }

        return Ok(new { Secret = secret, Message = "Key created successfully." });
    }

    [HttpPut("{keyId}/rename")]
    [RequiresPermission("api-keys:view")]
    public async Task<IActionResult> Rename(string keyId, [FromBody] RenameKeyRequest request)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        var orgId = ResolveTargetOrgId(user);

        if (!await IsAuthorizedForOrg(user, orgId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, "Caller is not authorized to modify API keys for this organization.");
        }

        if (string.IsNullOrWhiteSpace(request?.NewName))
        {
            return BadRequest("New key name cannot be empty.");
        }

        var result = await _dataService.RenameApiTokenForOrganization(orgId, keyId, request.NewName);
        if (!result.IsSuccess)
        {
            return BadRequest(result.Reason);
        }

        return Ok(new { Message = "Key renamed successfully." });
    }

    [HttpDelete("{keyId}")]
    [RequiresPermission("api-keys:delete")]
    public async Task<IActionResult> Delete(string keyId)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        var orgId = ResolveTargetOrgId(user);

        if (!await IsAuthorizedForOrg(user, orgId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, "Caller is not authorized to delete API keys for this organization.");
        }

        var deleteResult = await _dataService.DeleteApiTokenForOrganization(orgId, keyId);
        if (!deleteResult.IsSuccess)
        {
            return BadRequest(deleteResult.Reason);
        }

        return Ok(new { Message = "Key deleted successfully." });
    }

    private string ResolveTargetOrgId(ZepwireUser user, string? requestOrgId = null)
    {
        if (Request.Headers.TryGetOrganizationId(out var headerOrgId) && !string.IsNullOrWhiteSpace(headerOrgId))
        {
            return headerOrgId;
        }

        if (!string.IsNullOrWhiteSpace(requestOrgId))
        {
            return requestOrgId;
        }

        return user.OrganizationID;
    }

    private async Task<bool> IsAuthorizedForOrg(ZepwireUser user, string orgId)
    {
        if (user.IsServerAdmin)
        {
            return true;
        }

        if (!user.IsAdministrator)
        {
            return false;
        }

        if (string.Equals(user.OrganizationID, orgId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var targetOrgResult = await _dataService.GetOrganizationById(orgId);
        if (targetOrgResult.IsSuccess &&
            string.Equals(targetOrgResult.Value.ParentOrganizationId, user.OrganizationID, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    public class CreateKeyRequest
    {
        public string Name { get; set; } = string.Empty;
        public string? OrganizationId { get; set; }
    }

    public class RenameKeyRequest
    {
        public string NewName { get; set; } = string.Empty;
    }
}
```

---

### 4.4 Automated Unit Tests for Worker

#### A. New File: `Tests/Server.Tests/ApiKeysControllerTests.cs`
Create this new unit test file to thoroughly verify authorization and scoping:
```csharp
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Zepwire.Server.API;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Primitives;

namespace Zepwire.Server.Tests;

[TestClass]
public class ApiKeysControllerTests
{
    private Mock<IDataService> _mockDataService = null!;
    private Mock<ILogger<ApiKeysController>> _mockLogger = null!;
    private ApiKeysController _controller = null!;

    private ZepwireUser _serverAdmin = null!;
    private ZepwireUser _org1Admin = null!;
    private ZepwireUser _org1User = null!;
    private ZepwireUser _org2Admin = null!;

    [TestInitialize]
    public void Setup()
    {
        _mockDataService = new Mock<IDataService>();
        _mockLogger = new Mock<ILogger<ApiKeysController>>();

        _serverAdmin = new ZepwireUser
        {
            Id = "SA-1",
            UserName = "serveradmin@test.com",
            OrganizationID = "ORG-1",
            IsServerAdmin = true,
            IsAdministrator = true
        };

        _org1Admin = new ZepwireUser
        {
            Id = "O1A-1",
            UserName = "org1admin@test.com",
            OrganizationID = "ORG-1",
            IsServerAdmin = false,
            IsAdministrator = true
        };

        _org1User = new ZepwireUser
        {
            Id = "O1U-1",
            UserName = "org1user@test.com",
            OrganizationID = "ORG-1",
            IsServerAdmin = false,
            IsAdministrator = false
        };

        _org2Admin = new ZepwireUser
        {
            Id = "O2A-1",
            UserName = "org2admin@test.com",
            OrganizationID = "ORG-2",
            IsServerAdmin = false,
            IsAdministrator = true
        };

        _controller = new ApiKeysController(_mockDataService.Object, _mockLogger.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    private void SetCaller(ZepwireUser user)
    {
        var claims = new[] { new Claim(ClaimTypes.Name, user.UserName!) };
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
        _mockDataService.Setup(s => s.GetUserByName(user.UserName!)).ReturnsAsync(Result.Ok(user));
    }

    [TestMethod]
    public async Task GetAll_ServerAdmin_ReturnsApiTokensForTargetOrg()
    {
        SetCaller(_serverAdmin);
        _controller.Request.Headers["X-OrganizationId"] = "ORG-2";

        var tokens = new[] { new ApiToken { ID = "T-1", Name = "Org2Key", OrganizationID = "ORG-2" } };
        _mockDataService.Setup(s => s.GetApiTokensForOrganization("ORG-2")).Returns(tokens);

        var actionResult = await _controller.GetAll();
        var okResult = actionResult.Result as OkObjectResult;

        Assert.IsNotNull(okResult);
        Assert.AreEqual(200, okResult.StatusCode);
        Assert.AreEqual(tokens, okResult.Value);
    }

    [TestMethod]
    public async Task GetAll_OrgAdmin_OwnOrg_ReturnsApiTokens()
    {
        SetCaller(_org1Admin);
        _controller.Request.Headers["X-OrganizationId"] = "ORG-1";

        var tokens = new[] { new ApiToken { ID = "T-2", Name = "Org1Key", OrganizationID = "ORG-1" } };
        _mockDataService.Setup(s => s.GetApiTokensForOrganization("ORG-1")).Returns(tokens);

        var actionResult = await _controller.GetAll();
        var okResult = actionResult.Result as OkObjectResult;

        Assert.IsNotNull(okResult);
        Assert.AreEqual(200, okResult.StatusCode);
    }

    [TestMethod]
    public async Task GetAll_OrgAdmin_CrossOrg_ReturnsForbidden()
    {
        SetCaller(_org1Admin);
        _controller.Request.Headers["X-OrganizationId"] = "ORG-2"; // Not child, not own org

        _mockDataService.Setup(s => s.GetOrganizationById("ORG-2"))
            .ReturnsAsync(Result.Ok(new Organization { ID = "ORG-2", OrganizationName = "Org 2", ParentOrganizationId = null }));

        var actionResult = await _controller.GetAll();
        var statusResult = actionResult.Result as ObjectResult;

        Assert.IsNotNull(statusResult);
        Assert.AreEqual(StatusCodes.Status403Forbidden, statusResult.StatusCode);
    }

    [TestMethod]
    public async Task GetAll_NonAdminUser_ReturnsForbidden()
    {
        SetCaller(_org1User);
        _controller.Request.Headers["X-OrganizationId"] = "ORG-1";

        var actionResult = await _controller.GetAll();
        var statusResult = actionResult.Result as ObjectResult;

        Assert.IsNotNull(statusResult);
        Assert.AreEqual(StatusCodes.Status403Forbidden, statusResult.StatusCode);
    }

    [TestMethod]
    public async Task Create_OrgAdmin_CreatesTokenUnderTargetOrg()
    {
        SetCaller(_org1Admin);
        _controller.Request.Headers["X-OrganizationId"] = "ORG-1";

        _mockDataService.Setup(s => s.CreateApiTokenForOrganization("ORG-1", _org1Admin.UserName!, "NewKey", It.IsAny<string>()))
            .ReturnsAsync(Result.Ok(new ApiToken { ID = "T-NEW", Name = "NewKey", OrganizationID = "ORG-1" }));

        var result = await _controller.Create(new ApiKeysController.CreateKeyRequest { Name = "NewKey" });
        var okResult = result as OkObjectResult;

        Assert.IsNotNull(okResult);
        Assert.AreEqual(200, okResult.StatusCode);
    }

    [TestMethod]
    public async Task Create_CrossOrg_ReturnsForbidden()
    {
        SetCaller(_org1Admin);
        _controller.Request.Headers["X-OrganizationId"] = "ORG-2";

        _mockDataService.Setup(s => s.GetOrganizationById("ORG-2"))
            .ReturnsAsync(Result.Ok(new Organization { ID = "ORG-2", OrganizationName = "Org 2", ParentOrganizationId = null }));

        var result = await _controller.Create(new ApiKeysController.CreateKeyRequest { Name = "NewKey" });
        var statusResult = result as ObjectResult;

        Assert.IsNotNull(statusResult);
        Assert.AreEqual(StatusCodes.Status403Forbidden, statusResult.StatusCode);
    }

    [TestMethod]
    public async Task Rename_CrossOrg_ReturnsForbidden()
    {
        SetCaller(_org1Admin);
        _controller.Request.Headers["X-OrganizationId"] = "ORG-2";

        _mockDataService.Setup(s => s.GetOrganizationById("ORG-2"))
            .ReturnsAsync(Result.Ok(new Organization { ID = "ORG-2", OrganizationName = "Org 2", ParentOrganizationId = null }));

        var result = await _controller.Rename("T-ORG2", new ApiKeysController.RenameKeyRequest { NewName = "Hacked" });
        var statusResult = result as ObjectResult;

        Assert.IsNotNull(statusResult);
        Assert.AreEqual(StatusCodes.Status403Forbidden, statusResult.StatusCode);
    }

    [TestMethod]
    public async Task Delete_CrossOrg_ReturnsForbidden()
    {
        SetCaller(_org1Admin);
        _controller.Request.Headers["X-OrganizationId"] = "ORG-2";

        _mockDataService.Setup(s => s.GetOrganizationById("ORG-2"))
            .ReturnsAsync(Result.Ok(new Organization { ID = "ORG-2", OrganizationName = "Org 2", ParentOrganizationId = null }));

        var result = await _controller.Delete("T-ORG2");
        var statusResult = result as ObjectResult;

        Assert.IsNotNull(statusResult);
        Assert.AreEqual(StatusCodes.Status403Forbidden, statusResult.StatusCode);
    }
}
```

#### B. Integration Test in `Tests/Server.Tests/DataServiceTests.cs`
Add the following test method to `Tests/Server.Tests/DataServiceTests.cs`:
```csharp
    [TestMethod]
    public async Task ApiTokens_OrganizationScoping_MultiTenantIsolation()
    {
        // 1. Create token for Org 1
        var token1Result = await _dataService.CreateApiTokenForOrganization(
            _testData.Org1Id,
            _testData.Org1Admin1.UserName!,
            "Org1Token",
            "secretHash1");
        Assert.IsTrue(token1Result.IsSuccess);
        var token1 = token1Result.Value!;
        Assert.AreEqual(_testData.Org1Id, token1.OrganizationID);

        // 2. Create token for Org 2
        var token2Result = await _dataService.CreateApiTokenForOrganization(
            _testData.Org2Id,
            _testData.Org2Admin1.UserName!,
            "Org2Token",
            "secretHash2");
        Assert.IsTrue(token2Result.IsSuccess);
        var token2 = token2Result.Value!;
        Assert.AreEqual(_testData.Org2Id, token2.OrganizationID);

        // 3. Retrieval Scoping Isolation
        var org1Tokens = _dataService.GetApiTokensForOrganization(_testData.Org1Id);
        var org2Tokens = _dataService.GetApiTokensForOrganization(_testData.Org2Id);

        Assert.IsTrue(org1Tokens.Any(t => t.ID == token1.ID));
        Assert.IsFalse(org1Tokens.Any(t => t.ID == token2.ID));

        Assert.IsTrue(org2Tokens.Any(t => t.ID == token2.ID));
        Assert.IsFalse(org2Tokens.Any(t => t.ID == token1.ID));

        // 4. Cross-tenant Rename Rejection
        var crossRename = await _dataService.RenameApiTokenForOrganization(_testData.Org1Id, token2.ID, "TamperedName");
        Assert.IsFalse(crossRename.IsSuccess);
        Assert.AreEqual("API token not found.", crossRename.Reason);

        // 5. Cross-tenant Delete Rejection
        var crossDelete = await _dataService.DeleteApiTokenForOrganization(_testData.Org1Id, token2.ID);
        Assert.IsFalse(crossDelete.IsSuccess);
        Assert.AreEqual("Token not found.", crossDelete.Reason);

        // 6. Authorized Rename & Delete
        var validRename = await _dataService.RenameApiTokenForOrganization(_testData.Org2Id, token2.ID, "RenamedOrg2Token");
        Assert.IsTrue(validRename.IsSuccess);

        var validDelete = await _dataService.DeleteApiTokenForOrganization(_testData.Org2Id, token2.ID);
        Assert.IsTrue(validDelete.IsSuccess);

        var org2TokensAfter = _dataService.GetApiTokensForOrganization(_testData.Org2Id);
        Assert.IsFalse(org2TokensAfter.Any(t => t.ID == token2.ID));
    }
```

---

## 5. Verification Method

### 5.1 Build Verification
Execute from workspace root:
```bash
HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet build Server/Server.csproj --no-restore
```
**Expected Result**: Build succeeded with 0 errors and 0 warnings.

### 5.2 Unit Test Verification
Execute the newly added `ApiKeysControllerTests`:
```bash
HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet test Tests/Server.Tests/Server.Tests.csproj --filter "FullyQualifiedName~ApiKeysControllerTests" --no-restore
```
**Expected Result**: All 8 test methods pass (100%).

Execute the `DataServiceTests` multi-tenant scoping test:
```bash
HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet test Tests/Server.Tests/Server.Tests.csproj --filter "FullyQualifiedName~ApiTokens_OrganizationScoping" --no-restore
```
**Expected Result**: Passes (100%).

### 5.3 Invalidation Conditions
- An API token created for Org A is returned when querying `GetApiTokensForOrganization(orgBId)`.
- An Org A administrator passing `X-OrganizationId: OrgB` (where Org B is not a child of Org A) receives anything other than HTTP 403 Forbidden.
- A non-administrator user (`IsAdministrator == false && IsServerAdmin == false`) can create, view, rename, or delete API tokens.
- Renaming or deleting an API key in Org B succeeds when scoped to Org A.
