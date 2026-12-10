using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Zepwire.Shared;

namespace Zepwire.Agent.Services;

public interface IUpdateDownloader
{
    Task DownloadFile(string address, string fileName);
    Task DownloadFile(string address, string fileName, string? deviceVerificationToken);
}

public class UpdateDownloader : IUpdateDownloader
{
    private readonly TimeSpan _timeout = TimeSpan.FromHours(6);
    private readonly IHttpClientFactory _clientFactory;

    public UpdateDownloader(IHttpClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public async Task DownloadFile(string downloadUrl, string filePath)
        => await DownloadFile(downloadUrl, filePath, deviceVerificationToken: null);

    // F-03: update packages/hashes/scripts require the enrolled-device token.
    public async Task DownloadFile(string downloadUrl, string filePath, string? deviceVerificationToken)
    {
        using var client = _clientFactory.CreateClient();
        client.Timeout = _timeout;

        using var request = new HttpRequestMessage(HttpMethod.Get, downloadUrl);
        if (!string.IsNullOrWhiteSpace(deviceVerificationToken))
        {
            request.Headers.TryAddWithoutValidation(AppConstants.DeviceVerificationTokenHeaderName, deviceVerificationToken);
        }

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();

        await using var downloadStream = await response.Content.ReadAsStreamAsync();
        await using var fileStream = new FileStream(filePath, FileMode.Create);
        await downloadStream.CopyToAsync(fileStream);
    }
}