using System.Threading.Tasks;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Models;

namespace Zepwire.Server.Services.Domain;

public interface IAlertDataService
{
    Task AddAlert(string deviceId, string organizationId, string alertMessage, string? details = null);
    Task DeleteAlert(Alert alert);
    Task DeleteAllAlerts(string orgId, string? userName = null);
    Task<Result<Alert>> GetAlert(string alertId);
    Alert[] GetAlerts(string userId);
}
