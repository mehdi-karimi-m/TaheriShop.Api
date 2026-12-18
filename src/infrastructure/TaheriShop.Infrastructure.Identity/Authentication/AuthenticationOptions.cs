namespace TaheriShop.Infrastructure.Identity.Authentication;

public sealed class AuthenticationOptions
{
    public int ChallengeLifetimeMinutes { get; set; } = 5;
    public int MaximumChallengeAttempts { get; set; } = 5;
    public int SmsCooldownSeconds { get; set; } = 60;
}
