using System.Threading.Tasks;
using Zepwire.Shared.Dtos;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Models;
using Zepwire.Shared.ViewModels;

namespace Zepwire.Server.Services.Domain;

public interface IOrganizationDataService
{
    Task<Result<InviteLink>> AddInvite(string orgId, InviteViewModel invite);
    Task<Result> DeleteInvite(string orgId, string inviteId);
    InviteLink[] GetAllInviteLinks(string organizationId);
    Task<Result> JoinViaInvitation(string userName, string inviteId);
    Task<Result> DeleteOrganization(string orgId);
    Task<Result<Organization>> CreateOrganization(string name, string? parentOrgId = null);
    Task<MultiOrgOverviewDto> GetMultiOrgOverview(string? callerOrgId = null, bool isServerAdmin = false);
    Task<ServerTenantsDirectoryDto> GetServerTenantsDirectory();
    Task<OrganizationConfig> GetOrganizationConfig(string orgId);
    Task SaveOrganizationConfig(string orgId, OrganizationConfig config);
    Task<Result<BrandingInfo>> GetBrandingInfo(string organizationId);
    Task<Result<Organization>> GetDefaultOrganization();
    Task<Result<Organization>> GetOrganizationById(string organizationId);
    Task<Result<Organization>> GetOrganizationByUserName(string userName);
    int GetOrganizationCount();
    Task<int> GetOrganizationCountAsync();
    Task<Result<string>> GetOrganizationNameById(string organizationId);
    Task<Result<string>> GetOrganizationNameByUserName(string userName);
    Task ResetBranding(string organizationId);
    Task SetIsDefaultOrganization(string orgId, bool isDefault);
    Task UpdateBrandingInfo(string organizationId, string? productName, byte[]? iconBytes);
    Task UpdateBrandingInfo(string organizationId, string? productName, byte[]? iconBytes, string? primaryColor, string? secondaryColor);
    Task<Result> UpdateOrganizationName(string orgId, string newName);
}
