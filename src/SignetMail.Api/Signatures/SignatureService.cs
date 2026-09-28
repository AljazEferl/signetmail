using Microsoft.Extensions.Options;
using SignetMail.Core.Assignment;
using SignetMail.Core.Models;
using SignetMail.Core.Rendering;

namespace SignetMail.Api.Signatures;

public sealed class SignatureService(
    TemplateCatalog catalog,
    LiquidSignatureRenderer renderer,
    IOptions<SignetMailOptions> options)
{
    /// <param name="templateOverride">Samo za predogled: prisili predlogo ne glede na pravila.</param>
    /// <param name="organizationOverride">Samo za predogled: prisili profil organizacije.</param>
    public ValueTask<RenderedSignature> RenderAsync(
        UserProfile user,
        SignatureKind kind,
        string? templateOverride = null,
        string? organizationOverride = null)
    {
        var settings = options.Value;
        var selection = TemplateAssignment.Select(user, settings.Rules, settings.DefaultTemplate);
        var templateId = Blank(templateOverride) ?? selection.TemplateId;
        var organizationId = Blank(organizationOverride) ?? selection.OrganizationId;

        var template = catalog.Get(templateId)
                       ?? throw new KeyNotFoundException($"Predloga '{templateId}' ne obstaja.");
        var organization = OrganizationProfiles.Resolve(settings.Organization, Profiles(settings), organizationId);

        return renderer.RenderAsync(template, kind, user, organization);
    }

    internal static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Profiles(SignetMailOptions settings) =>
        settings.Organizations.ToDictionary(
            p => p.Key,
            p => (IReadOnlyDictionary<string, string>)p.Value,
            StringComparer.OrdinalIgnoreCase);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
