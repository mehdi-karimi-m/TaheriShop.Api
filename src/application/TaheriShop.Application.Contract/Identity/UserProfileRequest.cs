using System.ComponentModel.DataAnnotations;

namespace TaheriShop.Application.Contract.Identity;

public sealed record UserProfileRequest
{
    [Required]
    public string FirstName { get; init; } = string.Empty;

    [Required]
    public string LastName { get; init; } = string.Empty;

    [Required]
    public string MobileNumber { get; init; } = string.Empty;

    public string? LandlineNumber { get; init; }
    public string? Address { get; init; }

    [EmailAddress]
    public string? Email { get; init; }
}
