namespace Zepwire.Shared.Models;

public class OrganizationSummaryDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
    public int DeviceCount { get; set; }
    public int UserCount { get; set; }
}

public class MultiOrgOverviewDto
{
    public List<OrganizationSummaryDto> Organizations { get; set; } = [];
    public int MaxOrgCount { get; set; } = 1;
    public int CurrentOrgCount { get; set; } = 1;
    public bool IsMultiOrgEnabled { get; set; }
}
