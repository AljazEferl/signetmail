using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace SignetMail.Api.Security;

/// <summary>
/// Varnostne glave, omejitev števila zahtevkov in velikosti zahtevkov.
/// Vse deluje tudi za reverse proxyjem (Caddy); proxy doda še svoje glave in omejitve.
/// </summary>
public static class SecurityHardening
{
    /// <summary>
    /// CSP za portal: skripte samo iz lastnega izvora (brez inline), povezave samo na API in prijavo Microsoft.
    /// Slike podpisov so lahko na poljubnem https naslovu (logotipi, pasice), zato img-src https:.
    /// </summary>
    internal const string DocsCsp =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; " +
        "connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'; object-src 'none'";

    internal const string PortalCsp =
        "default-src 'self'; " +
        "script-src 'self' https://accounts.google.com/gsi/client; " +
        "style-src 'self' 'unsafe-inline' https://accounts.google.com/gsi/style; " +
        "img-src 'self' data: https:; " +
        "font-src 'self' data:; " +
        "connect-src 'self' https://login.microsoftonline.com https://*.microsoftonline.com https://accounts.google.com/gsi/; " +
        "frame-src 'self' about: blob: https://accounts.google.com/gsi/; " +
        "frame-ancestors 'none'; " +
        "base-uri 'none'; " +
        "form-action 'self'; " +
        "object-src 'none'";

    public static void AddSecurity(this WebApplicationBuilder builder, SignetMailOptions options)
    {
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            // Največja zahteva je slika logotipa (1 MB) ali predloga podpisa; večje zavrnemo že v Kestrelu.
            kestrel.Limits.MaxRequestBodySize = 2 * 1024 * 1024;
            kestrel.Limits.MaxRequestHeadersTotalSize = 32 * 1024;
            kestrel.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(15);
            kestrel.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(60);
        });

        var perMinute = options.Security.RateLimitPerMinute;
        if (perMinute <= 0)
        {
            return;
        }

        var anonymousPerMinute = Math.Max(1, options.Security.AnonymousRateLimitPerMinute);
        builder.Services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            // Ločeno po naslovu odjemalca. Javne poti brez prijave (klik na pasico, logotipi) imajo strožjo omejitev.
            limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
            {
                var ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                var anonymous = http.Request.Path.StartsWithSegments("/c") || http.Request.Path.StartsWithSegments("/uploads") || http.Request.Path.StartsWithSegments("/vcard") || http.Request.Path.StartsWithSegments("/g") || http.Request.Path.StartsWithSegments("/api/public");
                return RateLimitPartition.GetFixedWindowLimiter(
                    anonymous ? $"anon:{ip}" : $"all:{ip}",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = anonymous ? anonymousPerMinute : perMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    });
            });
        });
    }

    public static void UseSecurity(this WebApplication app, SignetMailOptions options)
    {
        if (options.Security.RateLimitPerMinute > 0)
        {
            app.UseRateLimiter();
        }

        if (!app.Environment.IsDevelopment())
        {
            // Za proxyjem (Caddy) je HTTPS že zaključen; HSTS pove brskalniku, naj nikoli ne uporabi http.
            app.UseHsts();
        }

        app.Use(async (context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers.XContentTypeOptions = "nosniff";
                if (!headers.ContainsKey("Referrer-Policy"))
                {
                    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                }

                headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
                // Portal: prijava z Googlom odpre okno accounts.google.com, ki mora rezultat vrniti portalu;
                // "same-origin" to povezavo prekine (belo okno). Google priporoča same-origin-allow-popups.
                headers["Cross-Origin-Opener-Policy"] = context.Request.Path.StartsWithSegments("/portal")
                    ? "same-origin-allow-popups"
                    : "same-origin";

                // Samo portal: Outlook add-in (/addin) mora biti vgradljiv v Outlook in nalaga Office.js.
                if (context.Request.Path.StartsWithSegments("/portal"))
                {
                    headers.ContentSecurityPolicy = PortalCsp;
                    headers.XFrameOptions = "DENY";
                }

                // Dokumentacija (/docs): statične strani brez inline skript in slogov.
                if (context.Request.Path.StartsWithSegments("/docs"))
                {
                    headers.ContentSecurityPolicy = DocsCsp;
                    headers.XFrameOptions = "DENY";
                }

                // Odgovori API-ja so osebni podatki: nikoli v skupni predpomnilnik.
                if (context.Request.Path.StartsWithSegments("/api") && !headers.ContainsKey("Cache-Control"))
                {
                    headers.CacheControl = "no-store";
                }

                return Task.CompletedTask;
            });

            await next();
        });
    }
}
