namespace Zepwire.Server.Services.Storage;

/// <summary>
/// Configuration for <see cref="IObjectStorage"/>, bound from the
/// <c>Storage</c> configuration section. Runtime values normally come from
/// server settings (Server Config tab); this section provides defaults.
/// </summary>
public sealed class ObjectStorageOptions
{
    public const string SectionName = "Storage";

    /// <summary><c>local</c> (default) or <c>s3</c> (any S3-compatible service).</summary>
    public string Provider { get; set; } = "local";

    /// <summary>Optional override of the local storage root. Empty = default AppData location.</summary>
    public string LocalRoot { get; set; } = string.Empty;

    public string Bucket { get; set; } = string.Empty;

    /// <summary>Custom S3-compatible endpoint URL. Empty = provider default.</summary>
    public string Endpoint { get; set; } = string.Empty;

    public string Region { get; set; } = "us-east-1";

    public string AccessKey { get; set; } = string.Empty;

    public string SecretKey { get; set; } = string.Empty;

    public bool IsS3 => string.Equals(Provider, "s3", StringComparison.OrdinalIgnoreCase);
}
