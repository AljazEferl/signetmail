using System.Net;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace SignetMail.Api.Tests;

public sealed class SecurityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Every_response_has_basic_security_headers_and_no_server_banner()
    {
        var client = await factory.CreateReadyClientAsync();
        using var response = await client.GetAsync("/health");

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("camera=()", response.Headers.GetValues("Permissions-Policy").Single());
        Assert.False(response.Headers.Contains("Server"));
    }

    [Fact]
    public async Task Portal_gets_a_strict_content_security_policy_and_cannot_be_framed()
    {
        var client = await factory.CreateReadyClientAsync();
        using var response = await client.GetAsync("/portal/config.json");

        var csp = response.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("script-src 'self'", csp);
        Assert.DoesNotContain("script-src 'self' 'unsafe-inline'", csp); // inline skripte niso dovoljene
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Contains("object-src 'none'", csp);
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }

    [Fact]
    public async Task Add_in_pages_are_not_given_the_portal_policy_because_Outlook_frames_them()
    {
        var client = await factory.CreateReadyClientAsync();
        using var response = await client.GetAsync("/health");

        Assert.False(response.Headers.Contains("Content-Security-Policy"));
        Assert.False(response.Headers.Contains("X-Frame-Options"));
    }

    [Fact]
    public async Task Documentation_gets_a_strict_policy_without_inline_scripts()
    {
        var client = await factory.CreateReadyClientAsync();
        using var response = await client.GetAsync("/docs/index.html");

        var csp = response.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("script-src 'self'", csp);
        Assert.DoesNotContain("unsafe-inline", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }

    [Fact]
    public async Task Api_responses_are_never_cached()
    {
        var client = await factory.CreateReadyClientAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/signature?kind=new");
        request.Headers.Add("X-SignetMail-Dev-User", "ana.novak@primer.si");
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Too_many_requests_from_one_address_get_429()
    {
        using var limited = new ApiFactory().WithWebHostBuilder(builder =>
            builder.UseSetting("SignetMail:Security:RateLimitPerMinute", "5"));
        var client = limited.CreateClient();

        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 12; i++)
        {
            using var response = await client.GetAsync("/health");
            codes.Add(response.StatusCode);
        }

        Assert.Contains(HttpStatusCode.TooManyRequests, codes);
    }

    [Fact]
    public async Task Click_link_has_a_stricter_anonymous_limit()
    {
        using var limited = new ApiFactory().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("SignetMail:Security:RateLimitPerMinute", "1000");
            builder.UseSetting("SignetMail:Security:AnonymousRateLimitPerMinute", "3");
        });
        var client = limited.CreateClient();

        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 8; i++)
        {
            using var response = await client.GetAsync($"/c/{Guid.NewGuid()}");
            codes.Add(response.StatusCode);
        }

        Assert.Contains(HttpStatusCode.NotFound, codes);
        Assert.Contains(HttpStatusCode.TooManyRequests, codes);
    }
}
