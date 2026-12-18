using System.ComponentModel.DataAnnotations;

namespace TaheriShop.Application.Contract.Identity;

public sealed record CaptchaProof(string? Token, Guid? ChallengeId, string? Answer);
public sealed record LoginRequest([Required] string UserName, [Required] string Password, [Required] CaptchaProof Captcha,
    bool UseRecoveryCode = false);
public sealed record CompleteLoginRequest(Guid ChallengeId, [Required] string Code, bool UseRecoveryCode = false);
public sealed record PasswordRequest([Required] string Password);
public sealed record AuthenticatorEnableRequest([Required] string Password, [Required] string Code);
public sealed record SmsChallengeRequest([Required] string Password, [Required] string Purpose);
public sealed record SmsEnableRequest(Guid ChallengeId, [Required] string Code);
public sealed record DisableTwoFactorRequest([Required] string Password, [Required] string Code,
    Guid? ChallengeId, bool UseRecoveryCode = false);
public sealed record CreateUserRequest([Required] string UserName, [Required] string Password,
    [Required] UserProfileRequest Profile, [Required] string Role);
public sealed record PermissionChangeRequest([Required] string Password, [Required] string Reason,
    [Required] Dictionary<string, bool> Overrides);
public sealed record SuspensionRequest([Required] string Password, [Required] string Reason, DateTime? UntilUtc, bool Indefinitely = false);
public sealed record CaptchaProviderRequest([Required] string Password, [Required] string Reason, [Required] string Provider);
