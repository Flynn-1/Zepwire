using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Zepwire.Agent.Services;

public interface IWakeOnLanService
{
    Task WakeDevice(string macAddress);
}

public class WakeOnLanService : IWakeOnLanService
{
    private readonly ILogger<WakeOnLanService> _logger;

    public WakeOnLanService(ILogger<WakeOnLanService> logger)
    {
        _logger = logger;
    }

    public async Task WakeDevice(string macAddress)
    {
        try
        {
            var cleanedMac = macAddress.Replace(":", "").Replace("-", "");
            var macBytes = Convert.FromHexString(cleanedMac);

            using var client = new UdpClient();
            client.EnableBroadcast = true;

            var macData = Enumerable
                .Repeat(macBytes, 16)
                .SelectMany(x => x);

            var packet = Enumerable
                .Repeat((byte)0xFF, 6)
                .Concat(macData)
                .ToArray();

            var broadcastAddress = IPAddress.Parse("255.255.255.255");
            // WOL uses UDP port 9. Note: standard local broadcasts do not cross router/subnet boundaries.
            var endpoint = new IPEndPoint(broadcastAddress, 9);
            await client.SendAsync(packet, packet.Length, endpoint);

            _logger.LogInformation(
                "WOL magic packet dispatched for MAC {Mac} to broadcast {Endpoint}. Note: WOL broadcasts require target device to be on the same local subnet.",
                macAddress,
                endpoint);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send Wake-on-LAN packet for MAC {Mac}", macAddress);
            throw;
        }
    }
}
