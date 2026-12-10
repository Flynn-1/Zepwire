using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Zepwire.Server.Models;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Enums;
using Zepwire.Shared.Models;

namespace Zepwire.Server.Services.Domain;

public interface IUserDataService
{
    bool AddUserToDeviceGroup(string orgId, string groupId, string userName, out string resultMessage);
    Task<bool> RemoveUserFromDeviceGroup(string orgId, string groupId, string userId);
    Task ChangeUserIsAdmin(string organizationId, string targetUserId, bool isAdmin, string callerUserId);
    Task<Result> CreateUser(string userEmail, bool isAdmin, string organizationId);
    Task<Result> DeleteUser(string orgId, string targetUserId);
    bool DoesUserExist(string userName);
    ZepwireUser[] GetAllUsersForServer();
    Task<ZepwireUser[]> GetAllUsersInOrganization(string orgId);
    Task<RolePermissionConfig> GetRolePermissions();
    Task SaveRolePermissions(RolePermissionConfig config);
    Task<Result<ZepwireUser>> GetUserById(string userId);
    Task<Result<ZepwireUser>> GetUserByName(string userName, Action<IQueryable<ZepwireUser>>? queryBuilder = null);
    Task<Result<ZepwireUserOptions>> GetUserOptions(string userName);
    Task<Result> UpdateUserOptions(string userName, ZepwireUserOptions options);
    Task SetDisplayName(ZepwireUser user, string displayName);
    Task SetIsServerAdmin(string targetUserId, bool isServerAdmin, string callerUserId);
    Task SetIsL1Technician(string targetUserId, bool isL1Tech, string callerUserId);
    Task<bool> TempPasswordSignIn(string email, string password);
    List<string> GetServerAdmins();
    Task<Result<ApiToken>> CreateApiToken(string userName, string tokenName, string secretHash, string? organizationId = null, ApiTokenScope scope = ApiTokenScope.None, DateTimeOffset? expiresAt = null);
    Task<Result> DeleteApiToken(string userName, string tokenId, string? organizationId = null);
    ApiToken[] GetAllApiTokens(string userId, string? organizationId = null);
    Task<Result<ApiToken>> GetApiKey(string keyId);
    Task<Result> RenameApiToken(string userName, string tokenId, string tokenName, string? organizationId = null);
    Task<bool> ValidateApiKey(string keyId, string apiSecret, string requestPath, string remoteIP);
}
