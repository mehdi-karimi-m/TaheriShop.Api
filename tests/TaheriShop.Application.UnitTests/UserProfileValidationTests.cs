using System.ComponentModel.DataAnnotations;
using TaheriShop.Application.Contract.Identity;

namespace TaheriShop.Application.UnitTests;

public class UserProfileValidationTests
{
    [Fact]
    public void Validate_OnlyRequiredProfileFieldsArePresent_Succeeds()
    {
        var profile = new UserProfileRequest
        {
            FirstName = "Example",
            LastName = "Customer",
            MobileNumber = "09120000000"
        };

        Assert.True(IsValid(profile));
    }

    [Theory]
    [InlineData("", "Customer", "09120000000")]
    [InlineData("Example", "", "09120000000")]
    [InlineData("Example", "Customer", "")]
    [InlineData("   ", "Customer", "09120000000")]
    [InlineData("Example", "   ", "09120000000")]
    [InlineData("Example", "Customer", "   ")]
    public void Validate_MissingRequiredField_IsRejected(string firstName, string lastName, string mobile)
    {
        var profile = new UserProfileRequest
        {
            FirstName = firstName,
            LastName = lastName,
            MobileNumber = mobile
        };

        Assert.False(IsValid(profile));
    }

    private static bool IsValid(UserProfileRequest profile) =>
        Validator.TryValidateObject(profile, new ValidationContext(profile), [], validateAllProperties: true);
}
