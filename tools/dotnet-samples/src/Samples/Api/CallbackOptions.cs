using System.ComponentModel.DataAnnotations;

namespace Samples.Api;

public sealed class CallbackOptions
{
    [Required, MinLength(1)] public required IReadOnlyList<string> AllowedHosts { get; init; }
}
