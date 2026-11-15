using Microsoft.Extensions.Options;

namespace SignetMail.Api.Legal;

public static class LegalEndpoints
{
    private const string Csp = "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    public static void MapLegal(this IEndpointRouteBuilder app)
    {
        // Javne pravne strani. Dokler podatki ponudnika niso izpolnjeni, jih ni (ne objavljamo besedil brez znanega ponudnika).
        app.MapGet("/legal/{page}", (string page, string? lang, HttpContext http, IOptions<SignetMailOptions> options) =>
        {
            // Strani so na voljo tudi brez vpisanih podatkov ponudnika; takrat besedilo govori o ponudniku opisno.
            var legal = options.Value.Legal;
            if (!LegalPages.IsKnown(page))
            {
                return Results.NotFound();
            }

            http.Response.Headers.ContentSecurityPolicy = Csp;
            http.Response.Headers.CacheControl = "public, max-age=300";
            return Results.Content(LegalPages.Render(page, lang == "en" ? "en" : "sl", legal), "text/html; charset=utf-8");
        }).AllowAnonymous();
    }
}
