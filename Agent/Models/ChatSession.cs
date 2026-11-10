using System.IO.Pipes;

namespace Zepwire.Agent.Models;

public class ChatSession
{
    public int ProcessID { get; set; }
    public NamedPipeClientStream? PipeStream { get; set; }
}
