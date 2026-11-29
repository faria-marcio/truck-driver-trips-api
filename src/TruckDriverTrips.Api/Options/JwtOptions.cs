using System.ComponentModel.DataAnnotations;

namespace TruckDriverTrips.Api.Options;

public sealed class JwtOptions : IValidatableObject
{
    public const string SectionName = "Jwt";

    [Required]
    [MinLength(32)]
    public string Key { get; set; } = string.Empty;

    [Required]
    public string Issuer { get; set; } = string.Empty;

    [Required]
    public string Audience { get; set; } = string.Empty;

    [Range(5, 1440)]
    public int AccessTokenMinutes { get; set; } = 60;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Key))
        {
            yield return new ValidationResult(
                "JWT signing key cannot be empty or whitespace.",
                [nameof(Key)]);
        }

        if (string.IsNullOrWhiteSpace(Issuer))
        {
            yield return new ValidationResult(
                "JWT issuer cannot be empty or whitespace.",
                [nameof(Issuer)]);
        }

        if (string.IsNullOrWhiteSpace(Audience))
        {
            yield return new ValidationResult(
                "JWT audience cannot be empty or whitespace.",
                [nameof(Audience)]);
        }
    }
}
