using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TaheriShop.Application.Contract.Messaging;

namespace TaheriShop.Infrastructure.Identity.Sms;

public static class SmsServiceCollectionExtensions
{
    public static IServiceCollection AddVerificationSms(this IServiceCollection services, IConfiguration configuration)
    {
        var provider = configuration["Sms:Provider"];
        if (!string.Equals(provider, "Kavenegar", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Configure a supported Sms:Provider before enabling SMS verification.");
        }

        services.Configure<KavenegarOptions>(configuration.GetSection("Sms:Kavenegar"));
        services.AddHttpClient<ISmsSender, KavenegarSmsSender>(client => client.Timeout = TimeSpan.FromSeconds(15))
            .RemoveAllLoggers();
        return services;
    }
}
