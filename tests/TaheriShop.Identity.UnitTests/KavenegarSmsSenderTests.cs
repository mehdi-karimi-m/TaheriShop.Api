using System.Net;
using Microsoft.Extensions.Options;
using TaheriShop.Infrastructure.Identity.Sms;

namespace TaheriShop.Identity.UnitTests;

public class KavenegarSmsSenderTests
{
    [Fact]
    public async Task Send_UsesVerificationTemplateAndPostBody()
    {
        var handler = new StubHandler(async request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.kavenegar.com/v1/test-key/verify/lookup.json", request.RequestUri!.ToString());
            var body = await request.Content!.ReadAsStringAsync();
            Assert.Contains("receptor=09120000000", body);
            Assert.Contains("token=123456", body);
            Assert.Contains("template=login-template", body);
            Assert.Contains("type=sms", body);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"return\":{\"status\":200}}")
            };
        });
        using var client = new HttpClient(handler);

        await new KavenegarSmsSender(client, new Settings()).SendVerificationCodeAsync("09120000000", "123456", default);

        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData("{\"return\":{\"status\":401}}")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"return\":{\"status\":\"200\"}}")]
    [InlineData("not-json")]
    public async Task Send_ProviderRejectsOrReturnsMalformedBody_ThrowsSanitizedFailure(string response)
    {
        using var client = new HttpClient(new StubHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(response)
        })));

        var error = await Assert.ThrowsAsync<SmsDeliveryException>(() =>
            new KavenegarSmsSender(client, new Settings()).SendVerificationCodeAsync("09120000000", "123456", default));

        Assert.DoesNotContain("test-key", error.ToString());
        Assert.DoesNotContain("09120000000", error.ToString());
        Assert.DoesNotContain("123456", error.ToString());
    }

    [Fact]
    public async Task Send_NetworkFailureDoesNotLeakProviderException()
    {
        using var client = new HttpClient(new StubHandler(_ => throw new HttpRequestException("test-key 09120000000 123456")));

        var error = await Assert.ThrowsAsync<SmsDeliveryException>(() =>
            new KavenegarSmsSender(client, new Settings()).SendVerificationCodeAsync("09120000000", "123456", default));

        Assert.Null(error.InnerException);
        Assert.DoesNotContain("test-key", error.ToString());
    }

    [Fact]
    public async Task Send_MissingCredentialsDoesNotMakeNetworkRequest()
    {
        var handler = new StubHandler(_ => throw new InvalidOperationException("Should not send"));
        using var client = new HttpClient(handler);
        var settings = new Settings { Value = new KavenegarOptions() };

        await Assert.ThrowsAsync<SmsDeliveryException>(() =>
            new KavenegarSmsSender(client, settings).SendVerificationCodeAsync("09120000000", "123456", default));
        Assert.Equal(0, handler.RequestCount);
    }

    private sealed class Settings : IOptionsSnapshot<KavenegarOptions>
    {
        public KavenegarOptions Value { get; init; } = new() { ApiKey = "test-key", VerificationTemplate = "login-template" };
        public KavenegarOptions Get(string? name) => Value;
    }

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return send(request);
        }
    }
}
