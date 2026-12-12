using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Transfer;

namespace Zepwire.Server.Services.Storage;

/// <summary>
/// Object storage backed by any S3-compatible service (self-hosted MinIO,
/// Cloudflare R2, Backblaze B2, AWS S3). Large or non-seekable uploads go
/// through multipart transfer automatically.
/// </summary>
public sealed class S3ObjectStorage : IObjectStorage, IDisposable
{
    private readonly IAmazonS3 _client;
    private readonly string _bucket;
    private readonly ILogger<S3ObjectStorage> _logger;

    public S3ObjectStorage(
        string bucket,
        string? endpointUrl,
        string region,
        string accessKey,
        string secretKey,
        ILogger<S3ObjectStorage> logger)
    {
        _bucket = bucket;
        _logger = logger;

        var credentials = new BasicAWSCredentials(accessKey, secretKey);
        var config = new AmazonS3Config();
        if (!string.IsNullOrWhiteSpace(endpointUrl))
        {
            config.ServiceURL = endpointUrl;
            config.ForcePathStyle = true;
            config.AuthenticationRegion = string.IsNullOrWhiteSpace(region) ? "us-east-1" : region;
        }
        else
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(
                string.IsNullOrWhiteSpace(region) ? "us-east-1" : region);
        }

        _client = new AmazonS3Client(credentials, config);
    }

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        ObjectKeyValidator.Validate(key);

        // TransferUtility handles multipart uploads and non-seekable streams.
        var upload = new TransferUtilityUploadRequest
        {
            BucketName = _bucket,
            Key = key,
            InputStream = content,
            ContentType = contentType,
            DisablePayloadSigning = false
        };

        var transfer = new TransferUtility(_client);
        await transfer.UploadAsync(upload, cancellationToken);
        _logger.LogDebug("Stored object {Key} in bucket {Bucket}.", key, _bucket);
    }

    public async Task<Stream?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        ObjectKeyValidator.Validate(key);
        try
        {
            var response = await _client.GetObjectAsync(_bucket, key, cancellationToken);
            return response.ResponseStream;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<Stream?> GetRangeAsync(string key, long offset, int count, CancellationToken cancellationToken = default)
    {
        ObjectKeyValidator.Validate(key);
        try
        {
            var request = new GetObjectRequest
            {
                BucketName = _bucket,
                Key = key,
                ByteRange = new ByteRange(offset, offset + count - 1)
            };
            var response = await _client.GetObjectAsync(request, cancellationToken);
            return response.ResponseStream;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        ObjectKeyValidator.Validate(key);
        try
        {
            await _client.GetObjectMetadataAsync(_bucket, key, cancellationToken);
            return true;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return false;
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        ObjectKeyValidator.Validate(key);
        await _client.DeleteObjectAsync(_bucket, key, cancellationToken);
    }

    public async Task<IReadOnlyList<ObjectInfo>> ListAsync(string prefix, CancellationToken cancellationToken = default)
    {
        ObjectKeyValidator.Validate(prefix);
        var results = new List<ObjectInfo>();
        string? continuationToken = null;

        do
        {
            var request = new ListObjectsV2Request
            {
                BucketName = _bucket,
                Prefix = prefix,
                ContinuationToken = continuationToken
            };

            var response = await _client.ListObjectsV2Async(request, cancellationToken);
            foreach (var obj in response.S3Objects)
            {
                results.Add(new ObjectInfo(
                    obj.Key,
                    obj.Size ?? 0,
                    obj.LastModified is { } modified ? new DateTimeOffset(modified) : DateTimeOffset.MinValue));
            }

            continuationToken = response.IsTruncated == true ? response.NextContinuationToken : null;
        }
        while (continuationToken is not null);

        return results;
    }

    public void Dispose() => _client.Dispose();
}
