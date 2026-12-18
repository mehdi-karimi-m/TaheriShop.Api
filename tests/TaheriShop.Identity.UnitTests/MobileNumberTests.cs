using TaheriShop.Infrastructure.Identity.Authentication;

namespace TaheriShop.Identity.UnitTests;

public class MobileNumberTests
{
    [Theory]
    [InlineData("09120000000")]
    [InlineData("+989120000000")]
    [InlineData("00989120000000")]
    [InlineData("۰۹۱۲-۰۰۰-۰۰۰۰")]
    [InlineData("٠٩١٢٠٠٠٠٠٠٠")]
    public void Normalize_EquivalentIranianMobileFormatsHaveOneIdentity(string input) =>
        Assert.Equal("+989120000000", MobileNumber.Normalize(input));

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("hello")]
    [InlineData("09+120000000")]
    public void Normalize_MissingOrMalformedNumberIsRejected(string input) => Assert.Null(MobileNumber.Normalize(input));
}
