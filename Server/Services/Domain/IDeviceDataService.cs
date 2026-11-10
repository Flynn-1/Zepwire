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
