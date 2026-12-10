namespace Zepwire.Shared;

public class AppConstants
{
    public const string DefaultProductName = "Zepwire";
    public const string DefaultPublisherName = "Zepwire Networks";
#if DEBUG
    public const string DebugOrgId = "e8f4ad87-4a4b-4da1-bcb2-1788eaeb80e8";
#endif
    public const int EmbeddedDataBlockLength = 256;
    /// <summary>
    /// Maximum allowed upload file size.
    /// IMPORTANT: This value MUST match Kestrel's MaxRequestBodySize
    /// and FormOptions.MultipartBodyLengthLimit configured in Server/Program.cs.
    /// </summary>
    public const long MaxUploadFileSize = 2_147_483_648; // 2 GB max upload size
    public const long MaxSignalRMessageSize = 67_108_864; // 64 MB max SignalR frame size
    public const double ScriptRunExpirationMinutes = 30;
    public const string ApiKeyHeaderName = "X-Api-Key";
    public const string ExpiringTokenHeaderName = "X-Expiring-Token";
    public const string DeviceVerificationTokenHeaderName = "X-Device-Verification-Token";
}
