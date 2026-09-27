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
    public ValueTask<RenderedSignature> RenderAsync(UserProfile user, SignatureKind kind)
    {
        var settings = options.Value;
        var templateId = TemplateAssignment.Resolve(user, settings.Rules, settings.DefaultTemplate);

        var template = catalog.Get(templateId)
                       ?? catalog.Get(settings.DefaultTemplate)
                       ?? throw new InvalidOperationException(
                           $"Predloga '{templateId}' ne obstaja, privzeta '{settings.DefaultTemplate}' tudi ne.");

        return renderer.RenderAsync(template, kind, user, settings.Organization);
    }
}
