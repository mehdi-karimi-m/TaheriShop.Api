using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Infrastructure.Identity.Authentication;

public sealed class ProfileValidator : IUserValidator<ApplicationUser>
{
    public async Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
    {
        var errors = new List<IdentityError>();
        if (string.IsNullOrWhiteSpace(user.FirstName)) errors.Add(new() { Code = "FirstNameRequired", Description = "First name is required." });
        if (string.IsNullOrWhiteSpace(user.LastName)) errors.Add(new() { Code = "LastNameRequired", Description = "Last name is required." });
        var mobile = MobileNumber.Normalize(user.PhoneNumber);
        if (mobile is null) errors.Add(new() { Code = "InvalidMobile", Description = "A valid mobile number is required." });
        else
        {
            user.PhoneNumber = mobile;
            if (await manager.Users.AnyAsync(other => other.Id != user.Id && other.PhoneNumber == mobile))
                errors.Add(new() { Code = "DuplicateMobile", Description = "Mobile number is already assigned to an account." });
        }
        if (user.Email is not null && !new EmailAddressAttribute().IsValid(user.Email))
            errors.Add(new() { Code = "InvalidEmail", Description = "Email address is invalid." });
        return errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed(errors.ToArray());
    }
}
