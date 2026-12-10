using Zepwire.Shared.Enums;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Zepwire.Shared.Entities;

public class SavedScript
{
    [Required]
    [MaxLength(524_288)]
    public string? Content { get; set; }

    [JsonIgnore]
    public ZepwireUser? Creator { get; set; }

    public string CreatorId { get; set; } = null!;

    [StringLength(200)]
    public string? FolderPath { get; set; }

    public bool GenerateAlertOnError { get; set; }

    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public Guid Id { get; set; }

    public bool IsPublic { get; set; }

    public bool IsQuickScript { get; set; }

    [StringLength(100)]
    [Required]
    public required string Name { get; set; }

    [JsonIgnore]
    public Organization? Organization { get; set; }

    public string? OrganizationID { get; set; }

    public bool SendEmailOnError { get; set; }

    private string? _sendErrorEmailTo;
    [EmailAddress]
    public string? SendErrorEmailTo
    {
        get => _sendErrorEmailTo;
        set => _sendErrorEmailTo = string.IsNullOrWhiteSpace(value) ? null : value;
    }

    public ScriptingShell Shell { get; set; }

    [JsonIgnore]
    public List<ScriptRun>? ScriptRuns { get; set; }

    [JsonIgnore]
    public List<ScriptResult>? ScriptResults { get; set; }
}
