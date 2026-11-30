using AppTemplate.Domain.Webhooks;
using Shouldly;

namespace AppTemplate.Api.Tests.Domain;

public sealed class WebhookUrlTests
{
    [Theory]
    [InlineData("https://good.example/hook", "good.example")]
    [InlineData("https://GOOD.example:8443/hook?x=1", "good.example")]
    [InlineData("http://localhost:9000/hook", "localhost")]
    [InlineData("http://127.0.0.1/hook", "127.0.0.1")]
    [InlineData("  https://good.example/hook  ", "good.example")]
    public void Create_AcceptableUrl_ExposesHost(string raw, string host)
        => WebhookUrl.Create(raw).AsT0.Host.ShouldBe(host);

    [Theory]
    [InlineData(null, "webhook_url.invalid")]
    [InlineData("", "webhook_url.invalid")]
    [InlineData("/hook", "webhook_url.invalid")]
    [InlineData("ftp://good.example/", "webhook_url.invalid")]
    [InlineData("https://good.example@evil.example/", "webhook_url.invalid")]
    [InlineData("https://good.example/#x", "webhook_url.invalid")]
    [InlineData("https://good.example/#", "webhook_url.invalid")]
    [InlineData("https://good.example./", "webhook_url.invalid")]
    [InlineData("https://good.example。/", "webhook_url.invalid")] // full-width dot
    [InlineData("https://evil.example／.good.example/", "webhook_url.invalid")] // parses, but has no ASCII form
    [InlineData("https://evil.example℀.good.example/", "webhook_url.invalid")]
    [InlineData("http://good.example/", "webhook_url.insecure")]
    [InlineData("http://localhost.evil.example/", "webhook_url.insecure")]
    public void Create_UnacceptableUrl_ReturnsError(string? raw, string code)
        => WebhookUrl.Create(raw).AsT1.Code.ShouldBe(code);

    [Fact]
    public void Create_2000Chars_Succeeds()
        => WebhookUrl.Create(UrlOfLength(2000)).AsT0.Value.Length.ShouldBe(2000);

    [Fact]
    public void Create_2001Chars_ReturnsTooLong()
        => WebhookUrl.Create(UrlOfLength(2001)).AsT1.Code.ShouldBe("webhook_url.too_long");

    // The stored value is the escaped form, so that is the length that must fit the column.
    [Fact]
    public void Create_EscapedFormOver2000Chars_ReturnsTooLong()
        => WebhookUrl.Create("https://good.example/" + new string('é', 500)).AsT1.Code.ShouldBe("webhook_url.too_long");

    private static string UrlOfLength(int length)
    {
        const string Prefix = "https://good.example/";
        return Prefix + new string('a', length - Prefix.Length);
    }
}
