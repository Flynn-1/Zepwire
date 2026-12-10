namespace Zepwire.Server.RateLimiting;

public static class PolicyNames
{
    public const string AgentUpdateDownloads = nameof(AgentUpdateDownloads);
    public const string Login = nameof(Login);
    public const string Register = nameof(Register);
    public const string Scripting = nameof(Scripting);
    public const string FileUpload = nameof(FileUpload);
    public const string RemoteControl = nameof(RemoteControl);
    public const string RtcSignal = nameof(RtcSignal);
    public const string PublicSupport = nameof(PublicSupport);
    public const string MdmProtocol = nameof(MdmProtocol);
}
