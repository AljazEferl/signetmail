using SignetMail.Core.Assignment;
using SignetMail.Core.Campaigns;
using SignetMail.Core.Models;
using SignetMail.Core.Rendering;

namespace SignetMail.Api.Signatures;

/// <summary>Nobeno pravilo se ne ujema z uporabnikom (ali pa so vsi ustrezni podpisi izklopljeni).</summary>
public sealed class NoSignatureAssignedException(string upn)
    : KeyNotFoundException($"Za uporabnika {upn} ni dodeljenega objavljenega podpisa.");

public sealed class SignatureService(SignatureConfigCache cache, LiquidSignatureRenderer renderer, CampaignStatsRecorder stats, Licensing.LicenseUsageRecorder usage, VcardLinks vcards, PersonalFields personal, TimeProvider time)
{
    /// <param name="templateOverride">Samo za predogled: prisili podpis (slug) ne glede na pravila.</param>
    /// <param name="organizationOverride">Samo za predogled: prisili organizacijo (slug).</param>
    /// <param name="publicBaseUrl">Javni naslov strežnika; z njim se sestavi sledilna povezava pasice kampanje. Brez njega pasice ni.</param>
    /// <param name="countInsertion">Res samo, ko se podpis vstavlja v novo sporočilo (add-in, agent), ne pri predogledih.</param>
    public async ValueTask<RenderedSignature> RenderAsync(
        UserProfile user,
        SignatureKind kind,
        string? templateOverride = null,
        string? organizationOverride = null,
        string? publicBaseUrl = null,
        bool countInsertion = false,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await cache.GetAsync(cancellationToken);
        var selection = Select(snapshot, user, time.GetUtcNow());

        var templateSlug = Blank(templateOverride) ?? selection?.TemplateId ?? throw new NoSignatureAssignedException(user.UserPrincipalName);
        var organizationSlug = Blank(organizationOverride) ?? selection?.OrganizationId ?? snapshot.RootOrganizationSlug;

        var template = snapshot.LiveTemplates.GetValueOrDefault(templateSlug)
                       ?? throw new KeyNotFoundException($"Objavljen podpis '{templateSlug}' ne obstaja.");
        var organization = snapshot.OrganizationFields.GetValueOrDefault(organizationSlug)
                           ?? throw new KeyNotFoundException($"Organizacija '{organizationSlug}' ne obstaja.");

        if (publicBaseUrl is not null)
        {
            user = user with { VcardUrl = await vcards.UrlAsync(publicBaseUrl, user, cancellationToken) };
        }

        var mine = await personal.ValuesForAsync(user.UserPrincipalName, cancellationToken);
        if (mine.Count > 0)
        {
            user = user with { Personal = mine };
        }

        var rendered = await renderer.RenderAsync(template, kind, user, organization);
        if (countInsertion)
        {
            usage.Record(user);
        }

        if (publicBaseUrl is null || CampaignSelector.Select(user, snapshot.Campaigns, kind, time.GetUtcNow()) is not { } campaign)
        {
            return rendered;
        }

        // Pasica je del podpisa, zato je vključena tudi v odtis (hash): add-in in agent ob začetku ali koncu kampanje podpis posodobita.
        var (html, text) = CampaignBanner.Append(
            rendered.Html, rendered.Text, $"{publicBaseUrl.TrimEnd('/')}/c/{campaign.Id}", campaign.BannerUrl, campaign.AltText);
        if (countInsertion)
        {
            stats.RecordServed(campaign.Id);
        }

        return rendered with { Html = html, Text = text, Hash = SignatureHasher.Compute(html, text) };
    }

    /// <summary>Katero pravilo velja za uporabnika ob <paramref name="now"/> (akcije izven svojega okna se preskočijo); null = nobeno.</summary>
    public static TemplateSelection? Select(SignatureSnapshot snapshot, UserProfile user, DateTimeOffset now)
    {
        var selection = TemplateAssignment.Select(user, snapshot.Rules, fallbackTemplate: "", now);
        return selection.TemplateId.Length == 0 ? null : selection;
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
