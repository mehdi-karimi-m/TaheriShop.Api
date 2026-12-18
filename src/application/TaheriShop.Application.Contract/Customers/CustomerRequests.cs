using System.ComponentModel.DataAnnotations;
using TaheriShop.Application.Contract.Identity;

namespace TaheriShop.Application.Contract.Customers;

public sealed record CreateCustomerRequest([Required] string UserName, [Required] string Password,
    [Required] UserProfileRequest Profile, string OpeningBalance = "0", string? OpeningBalanceReason = null);
public sealed record UpdateCustomerRequest([Required] UserProfileRequest Profile, Guid Version, [Required, MaxLength(1000)] string Reason);
public sealed record SetCustomerStatusRequest(bool IsActive, Guid Version, [Required, MaxLength(1000)] string Reason);
