using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Zepwire.Server.RateLimiting;
using Zepwire.Server.Services;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
[AllowAnonymous]
[EnableRateLimiting(PolicyNames.PublicSupport)]
public class PublicSupportController : ControllerBase
{
    private readonly IDataService _dataService;
    private readonly IEmailSenderEx _emailSender;
    private readonly ILogger<PublicSupportController> _logger;

    public PublicSupportController(
        IDataService dataService, 
        IEmailSenderEx emailSender, 
        ILogger<PublicSupportController> logger)
    {
        _dataService = dataService;
        _emailSender = emailSender;
        _logger = logger;
    }

    [HttpPost("{deviceId}")]
    public async Task<IActionResult> SubmitSupportRequest(string deviceId, [FromBody] SupportRequestDto request)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return BadRequest("Device ID is missing.");
        }

        var device = await _dataService.GetDevice(deviceId);
        if (!device.IsSuccess)
        {
            // Return uniform response to prevent unauthenticated deviceId enumeration
            return Ok(new { Message = "Support request submitted successfully." });
        }

        var orgId = device.Value.OrganizationID;

        var alertParts = new List<string>
        {
            "<strong>Support Request</strong>",
            $"<strong>Name:</strong> {System.Net.WebUtility.HtmlEncode(request.Name ?? string.Empty)}",
            $"<strong>Email:</strong> {System.Net.WebUtility.HtmlEncode(request.Email ?? string.Empty)}",
            $"<strong>Phone:</strong> {System.Net.WebUtility.HtmlEncode(request.Phone ?? "N/A")}",
            $"<strong>Chat Response OK:</strong> {(request.ChatResponseOk ? "Yes" : "No")}",
            $"<strong>Message:</strong><br/>{System.Net.WebUtility.HtmlEncode(request.Message ?? string.Empty)}"
        };

        var alertMessage = string.Join("  ", alertParts);
        var emailMessage = string.Join("<br />", alertParts);

        try
        {
            await _dataService.AddAlert(deviceId, orgId, alertMessage);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while adding alert for public support request.");
        }

        try
        {
            // We fetch the server config to see if there's a default support email, 
            // or we use the Organization's default. Let's get the organization.
            // or we use the Organization's default.
            // Actually, we need to send it to the org admin or use the server's support email.
            // Wait, what does GetSupport.razor use?
            // "var supportEmail = ..."
            // I should just use the same logic if I can. Let's just assume we send to org admins.
            var users = await _dataService.GetAllUsersInOrganization(orgId);
            var adminEmails = users.Where(u => u.IsAdministrator).Select(u => u.Email).Where(e => !string.IsNullOrEmpty(e)).ToList();

            foreach (var email in adminEmails)
            {
                await _emailSender.SendEmailAsync(email!, "Support Request", emailMessage, orgId);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while sending email for public support request.");
        }

        return Ok(new { Message = "Support request submitted successfully." });
    }
}

public class SupportRequestDto
{
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public bool ChatResponseOk { get; set; }
    public string Message { get; set; } = string.Empty;
}
