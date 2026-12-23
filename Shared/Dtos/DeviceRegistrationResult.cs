namespace Zepwire.Shared.Dtos;

public class DeviceRegistrationResult
{
    public bool IsSuccess { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public string OrganizationId { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string? IssuedVerificationToken { get; set; }

    public static implicit operator bool(DeviceRegistrationResult? result) => result?.IsSuccess ?? false;
}
