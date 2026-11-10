using Zepwire.Shared.Dtos;
using System.Threading.Tasks;

namespace Zepwire.Agent.Interfaces;

public interface IDeviceInformationService
{
    Task<DeviceClientDto> CreateDevice(string deviceId, string orgId);
}
