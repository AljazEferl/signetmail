using SignetMail.Core.Assignment;
using SignetMail.Core.Models;
using SignetMail.Core.Rendering;

namespace SignetMail.Api.Signatures;

/// <summary>Nobeno pravilo se ne ujema z uporabnikom (ali pa so vsi ustrezni podpisi izklopljeni).</summary>
public sealed class NoSignatureAssignedException(string upn)
    : KeyNotFoundException($"Za uporabnika {upn} ni dodeljenega objavljenega podpisa.");

public sealed class SignatureService(SignatureConfigCache cache, LiquidSignatureRenderer renderer, TimeProvider time)
{
    /// <param name="templateOverride">Samo za predogled: prisili podpis (slug) ne glede na pravila.</param>
    /// <param name="organizationOverride">Samo za predogled: prisili organizacijo (slug).</param>
    public async ValueTask<RenderedSignature> RenderAsync(
        UserProfile user,
        SignatureKind kind,
        string? templateOverride = null,
        string? organizationOverride = null,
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

        return await renderer.RenderAsync(template, kind, user, organization);
    }

    /// <summary>Katero pravilo velja za uporabnika ob <paramref name="now"/> (akcije izven svojega okna se preskočijo); null = nobeno.</summary>
    public static TemplateSelection? Select(SignatureSnapshot snapshot, UserProfile user, DateTimeOffset now)
    {
        var selection = TemplateAssignment.Select(user, snapshot.Rules, fallbackTemplate: "", now);
        return selection.TemplateId.Length == 0 ? null : selection;
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
