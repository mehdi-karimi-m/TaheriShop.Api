using System.Text;

namespace TaheriShop.Infrastructure.Identity.Authentication;

public static class MobileNumber
{
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var result = new StringBuilder();
        foreach (var character in value.Trim())
        {
            if (char.IsWhiteSpace(character) || character is '-' or '(' or ')') continue;
            var digit = char.GetNumericValue(character);
            if (digit is >= 0 and <= 9 && digit == Math.Truncate(digit)) result.Append((char)('0' + (int)digit));
            else if (character == '+' && result.Length == 0) result.Append(character);
            else return null;
        }
        var normalized = result.ToString();
        if (normalized.StartsWith("00", StringComparison.Ordinal)) normalized = "+" + normalized[2..];
        if (normalized.StartsWith("09", StringComparison.Ordinal) && normalized.Length == 11) normalized = "+98" + normalized[1..];
        var digits = normalized.TrimStart('+');
        return digits.Length is >= 7 and <= 15 && digits.All(char.IsAsciiDigit) ? normalized : null;
    }
}
