using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;
using Zepwire.Shared.Enums;

namespace Zepwire.Shared.Entities;

public class ApiToken
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public string ID { get; set; } = null!;

    public DateTimeOffset? LastUsed { get; set; }

    [StringLength(200)]
    public string? Name { get; set; }

    [JsonIgnore]
    public Organization? Organization { get; set; }

    public string OrganizationID { get; set; } = null!;

    [JsonIgnore]
    public string? Secret { get; set; }

    /// <summary>
    /// Permission scope for this token. Defaults to <see cref="ApiTokenScope.None"/>
    /// (least privilege) so explicit scope selection is required on creation.
    /// </summary>
    public ApiTokenScope Scope { get; set; } = ApiTokenScope.None;

    /// <summary>
    /// Optional expiry date/time.  <c>null</c> means the token never expires.
    /// </summary>
    public DateTimeOffset? ExpiresAt { get; set; }
}

