using System.ComponentModel.DataAnnotations;

namespace Samples.Api;

public sealed class WebhookOptions
{
    [Required, MinLength(32)] public required string Secret { get; init; }
}
