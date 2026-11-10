namespace Zepwire.Shared.Models;

public class ServerTenantsDirectoryDto
{
    public int TotalOrganizations { get; set; }
    public int TotalRootOrganizations { get; set; }
    public int TotalMspProviders { get; set; }
    public int TotalSingleTenants { get; set; }
    public int TotalChildOrganizations { get; set; }
    public int TotalDevices { get; set; }
    public int TotalUsers { get; set; }
    public List<RootTenantDetailDto> Tenants { get; set; } = [];
}

public class RootTenantDetailDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
    public bool IsMspAccount { get; set; }
    public string SubscriptionLicense { get; set; } = string.Empty;
    public int DeviceCount { get; set; }
    public int UserCount { get; set; }
    public string PrimaryAdminEmail { get; set; } = string.Empty;
    public List<ChildTenantDetailDto> ChildWorkspaces { get; set; } = [];
}

public class ChildTenantDetailDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int DeviceCount { get; set; }
    public int UserCount { get; set; }
}
