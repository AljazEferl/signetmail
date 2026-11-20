using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api.Addin;
using SignetMail.Api.Data;

namespace SignetMail.Api.Pilots;

/// <param name="Company">Ime podjetja, kot ga vpiše oseba.</param>
/// <param name="Domain">Glavna e-poštna domena, npr. acme.si.</param>
/// <param name="Slug">Želena poddomena; če je prazna, jo izpeljemo iz domene.</param>
/// <param name="AcceptTerms">Mora biti true: brez tega prijave ne zapišemo.</param>
public sealed record PilotRequestInput(string Company, string Domain, string ContactName, string ContactEmail, string? Slug, string? Platform, bool AcceptTerms);

/// <summary>
/// Prijava podjetja na pilot. Oddaja obrazca NE ustvari instance — zapiše se zahteva, ki jo ponudnik pregleda.
/// Tako ostane podpis pogodbe o obdelavi podatkov človeška odločitev in nihče ne more zaganjati vsebnikov na strežniku.
/// Stranka takoj dobi naslov strani za uvajanje, kjer so koraki za registracijo aplikacije v njenem najemniku.
/// </summary>
public static class PilotEndpoints
{
    /// <summary>Politika CORS za obrazec na predstavitveni strani; registrira jo Program.cs.</summary>
    public const string FormCorsPolicy = "SignetMailPilotForm";

    public static readonly Regex SlugPattern = new("^[a-z0-9][a-z0-9-]{1,30}$", RegexOptions.Compiled);
    private static readonly Regex DomainPattern = new(@"^(?=.{4,253}$)([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,}$", RegexOptions.Compiled);

    public static void MapPilots(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/public/pilot-request", Submit).AllowAnonymous().RequireRateLimiting("pilot").RequireCors(FormCorsPolicy);
        app.MapGet("/uvod/{token}", OnboardingEndpoints.Page).AllowAnonymous();
        app.MapPost("/api/public/pilot-request/{token}/entra", OnboardingEndpoints.SaveEntra).AllowAnonymous().RequireRateLimiting("pilot-onboarding");
        app.MapPost("/api/public/pilot-request/{token}/google", OnboardingEndpoints.SaveGoogle).AllowAnonymous().RequireRateLimiting("pilot-onboarding");
        app.MapGet("/api/public/pilot-request/{token}/cert", OnboardingEndpoints.Certificate).AllowAnonymous().RequireRateLimiting("pilot-onboarding");
        app.MapGet("/api/public/pilot-request/{token}/status", OnboardingEndpoints.Status).AllowAnonymous().RequireRateLimiting("pilot-onboarding");
    }

    private static async Task<IResult> Submit(PilotRequestInput input, HttpContext http, SignetMailDbContext db,
        IOptions<SignetMailOptions> options, TimeProvider time, CancellationToken ct)
    {
        var pilots = options.Value.Pilots;
        if (!pilots.Enabled)
        {
            return Results.NotFound();
        }


        // Privolitev je razlog, da zahtevo sploh zapišemo; brez nje ni ne pogodbe ne podatkov.
        if (!input.AcceptTerms)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["acceptTerms"] = ["Brez potrditve pogojev in DPA prijave ne moremo sprejeti."] });
        }

        var company = (input.Company ?? "").Trim();
        var domain = (input.Domain ?? "").Trim().ToLowerInvariant().TrimEnd('.');
        var contactName = (input.ContactName ?? "").Trim();
        var contactEmail = (input.ContactEmail ?? "").Trim();

        var errors = new Dictionary<string, string[]>();
        if (company.Length is < 2 or > 200) errors["company"] = ["Vpišite ime podjetja."];
        if (!DomainPattern.IsMatch(domain)) errors["domain"] = ["Vpišite veljavno domeno, npr. acme.si."];
        if (contactName.Length is < 2 or > 200) errors["contactName"] = ["Vpišite ime in priimek."];
        if (!contactEmail.Contains('@', StringComparison.Ordinal) || contactEmail.Length > 256) errors["contactEmail"] = ["Vpišite veljaven e-naslov."];

        // Platforma odloči, katera navodila dobi stranka na strani za uvajanje; privzeto Microsoft 365.
        var platform = (input.Platform ?? "entra").Trim().ToLowerInvariant();
        if (platform is not ("entra" or "google")) errors["platform"] = ["Izberite Microsoft 365 ali Google Workspace."];

        var slug = (input.Slug ?? "").Trim().ToLowerInvariant();
        if (slug.Length == 0)
        {
            slug = new string(domain.Split('.')[0].Where(char.IsLetterOrDigit).ToArray());
        }

        if (!SlugPattern.IsMatch(slug)) errors["slug"] = ["Ime poddomene: male črke, številke in vezaj, 2–31 znakov."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);

        if (await db.PilotRequests.AnyAsync(r => r.Slug == slug, ct))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["slug"] = ["Ta poddomena je že zasedena, izberite drugo."] });
        }

        // Zapora proti zasipanju: ko čaka preveč prijav, obrazec zapremo, namesto da bi nabiral vrsto, ki je nihče ne obdela.
        var pending = await db.PilotRequests.CountAsync(r => r.Status == PilotRequestStatus.New, ct);
        if (pending >= pilots.MaxPending)
        {
            return Results.Problem("Trenutno sprejemamo toliko pilotov, kolikor jih zmoremo spremljati. Pišite nam in vas uvrstimo na vrsto.", statusCode: 503);
        }

        var now = time.GetUtcNow().UtcDateTime;
        var request = new PilotRequest
        {
            Slug = slug,
            Host = string.IsNullOrWhiteSpace(pilots.BaseDomain) ? slug : $"{slug}.{pilots.BaseDomain}",
            Company = company,
            Domain = domain,
            ContactName = contactName,
            ContactEmail = contactEmail,
            Platform = platform,
            TermsAcceptedUtc = now,
            TermsVersion = options.Value.Legal.TermsVersion,
            Token = NewToken(),
            CreatedUtc = now,
        };
        db.PilotRequests.Add(request);
        await db.SaveChangesAsync(ct);

        var baseUrl = AddinEndpoints.PublicBaseUrl(http, options.Value);
        return Results.Ok(new { onboardingUrl = $"{baseUrl}/uvod/{request.Token}", host = request.Host });
    }

    /// <summary>Žeton je edino, kar varuje stran za uvajanje, zato je dovolj dolg, da ga ni mogoče uganiti.</summary>
    internal static string NewToken() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
}
