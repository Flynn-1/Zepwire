using Zepwire.Shared.Enums;
using Zepwire.Shared.Models;

namespace Zepwire.Server.Models.Messages;

public record PowerShellCompletionsMessage(PwshCommandCompletion Completion, CompletionIntent Intent);