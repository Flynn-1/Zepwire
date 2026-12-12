using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Zepwire.Shared.Dtos;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Enums;
using Zepwire.Shared.Models;

namespace Zepwire.Server.Services.Domain;

public interface IDeviceDataService
{
    Task<Result<DeviceGroup>> AddDeviceGroup(string orgId, DeviceGroup deviceGroup);
    Task<Result> AddDeviceToGroup(string deviceId, string groupId);
    Task<Result<Device>> AddOrUpdateDevice(DeviceClientDto device);

    /// <summary>
    /// Applies a batch of heartbeat DTOs in a single transaction (one query
    /// for devices, one for organizations, one save). Unknown devices and
    /// devices whose stored organization no longer exists are skipped and
    /// logged, never created. Returns the number of devices updated.
    /// </summary>
    Task<int> AddOrUpdateDevicesBatchAsync(IReadOnlyList<DeviceClientDto> devices);
    /// <summary>
    /// Issues a one-time enrolment secret for the given device ID + organization
    /// (creating a token-less placeholder device record if none exists) and
    /// returns the plaintext secret exactly once. The secret is delivered to
    /// the agent via its protected identity store; only its SHA-256 hash is
    /// persisted. Callers must be authorized admins (F-01).
    /// </summary>
    Task<Result<(Device Device, string EnrollmentSecret)>> IssueDeviceEnrollmentSecret(string deviceId, string organizationId, DateTimeOffset? graceUntil = null);
    /// <summary>Records (rate-limited per source IP) a refused first-connect attempt for technician review (F-01).</summary>
    Task RecordPendingDeviceRequest(DeviceClientDto device, string? sourceIp, string reason);
    Task<PendingDeviceRequest[]> GetPendingDeviceRequests(string organizationId);
    /// <summary>Approves a pending request by issuing an enrolment secret for its claimed device ID/org (F-01).</summary>
    Task<Result<(Device Device, string EnrollmentSecret)>> ApprovePendingDeviceRequest(string pendingRequestId, string organizationId);
    Task<Result> DismissPendingDeviceRequest(string pendingRequestId, string organizationId);
    Task<Result<Device>> CreateDevice(DeviceSetupOptions options);
    Task<Result> DeleteDeviceGroup(string orgId, string deviceGroupId);
    void DeviceDisconnected(string deviceId);
    bool DoesUserHaveAccessToDevice(string deviceId, ZepwireUser zepwireUser);
    bool DoesUserHaveAccessToDevice(string deviceId, string zepwireUserId);
    string[] FilterDeviceIdsByUserPermission(string[] deviceIds, ZepwireUser zepwireUser);
    string[] FilterUsersByDevicePermission(IEnumerable<string> userIds, string deviceId);
    Device[] GetAllDevices(string orgId);
    Task<Result<Device>> GetDevice(string deviceId, Action<IQueryable<Device>>? queryBuilder = null);
    Task<Result<Device>> GetDevice(string orgId, string deviceId);
    int GetDeviceCount();
    int GetDeviceCount(ZepwireUser user);
    Task<Result<DeviceGroup>> GetDeviceGroup(string deviceGroupId, bool includeDevices = false, bool includeUsers = false);
    DeviceGroup[] GetDeviceGroups(string username);
    DeviceGroup[] GetDeviceGroupsForOrganization(string organizationId);
    List<Device> GetDevices(IEnumerable<string> deviceIds);
    Device[] GetDevicesForOrganization(string organizationId);
    Device[] GetDevicesForUser(string userName);
    int GetTotalDevices();
    void RemoveDevices(string[] deviceIds);
    Task SetAllDevicesNotOnline();
    void SetServerVerificationToken(string deviceId, string verificationToken);
    Task<Result<Device>> UpdateDevice(DeviceSetupOptions deviceOptions, string organizationId);
    Task UpdateDevice(string deviceId, string? tag, string? alias, string? deviceGroupId, string? notes);
    Task UpdateTags(string deviceID, string tags);
    Task<QueuedCommand> QueueCommand(string deviceId, string orgId, ScriptingShell shell, string command, string senderUsername, string senderConnectionId, bool runAsSystem);
    Task<List<QueuedCommand>> GetPendingQueuedCommands(string deviceId);
    Task MarkQueuedCommandExecuted(string id);
}
