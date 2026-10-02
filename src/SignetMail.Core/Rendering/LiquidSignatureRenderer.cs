using System.Text.Encodings.Web;
using System.Text.Unicode;
using Fluid;
using SignetMail.Core.Html;
using SignetMail.Core.Models;

namespace SignetMail.Core.Rendering;

public sealed class TemplateCompilationException(string templateId, string part, string error)
    : Exception($"Predloga '{templateId}' ({part}) se ne prevede: {error}")
{
    public string TemplateId { get; } = templateId;
    public string Part { get; } = part;
}

/// <summary>Prevedena predloga, pripravljena za hitro renderiranje (prevede se enkrat, uporabi velikokrat).</summary>
public sealed class CompiledSignatureTemplate
{
    internal CompiledSignatureTemplate(string id, IFluidTemplate newHtml, IFluidTemplate newText, IFluidTemplate replyHtml, IFluidTemplate replyText)
    {
        Id = id;
        NewHtml = newHtml;
        NewText = newText;
        ReplyHtml = replyHtml;
        ReplyText = replyText;
    }

    public string Id { get; }
    internal IFluidTemplate NewHtml { get; }
    internal IFluidTemplate NewText { get; }
    internal IFluidTemplate ReplyHtml { get; }
    internal IFluidTemplate ReplyText { get; }
}

/// <summary>
/// Renderira podpise iz Liquid predlog (knjižnica Fluid).
/// Vse vrednosti se v HTML verziji samodejno HTML-kodirajo, zato vsebina iz AD
/// (npr. "&lt;script&gt;" v funkciji) ne more pokvariti ali zlorabiti podpisa.
/// </summary>
/// <remarks>Instanca je varna za sočasno uporabo; registriraj jo kot singleton.</remarks>
public sealed class LiquidSignatureRenderer
{
    // Slovenske črke (č, š, ž …) ostanejo berljive namesto &#x10D; entitet.
    private static readonly HtmlEncoder HtmlEncoder = HtmlEncoder.Create(UnicodeRanges.All);

    private readonly FluidParser _parser = new();
    private readonly TemplateOptions _options = new();

    public CompiledSignatureTemplate Compile(SignatureTemplateSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var newHtml = Parse(source.Id, "new.html", source.NewHtml);
        var newText = Parse(source.Id, "new.txt", source.NewText);
        var replyHtml = source.ReplyHtml is null ? newHtml : Parse(source.Id, "reply.html", source.ReplyHtml);
        var replyText = source.ReplyText is null ? newText : Parse(source.Id, "reply.txt", source.ReplyText);

        return new CompiledSignatureTemplate(source.Id, newHtml, newText, replyHtml, replyText);
    }

    public async ValueTask<RenderedSignature> RenderAsync(
        CompiledSignatureTemplate template,
        SignatureKind kind,
        UserProfile user,
        IReadOnlyDictionary<string, string>? organization = null)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(user);

        var context = new TemplateContext(_options);
        context.SetValue("user", SignatureModel.FromUser(user));
        context.SetValue("org", SignatureModel.FromOrganization(organization));

        var (htmlTemplate, textTemplate) = kind == SignatureKind.Reply
            ? (template.ReplyHtml, template.ReplyText)
            : (template.NewHtml, template.NewText);

        // Pravila iz <style> se prenesejo v atribute style (odjemalci blokov <style> v podpisu običajno ne upoštevajo).
        var html = CssInliner.Inline((await htmlTemplate.RenderAsync(context, HtmlEncoder)).Trim());
        var text = (await textTemplate.RenderAsync(context, NullEncoder.Default)).Trim();

        return new RenderedSignature(template.Id, kind, html, text, SignatureHasher.Compute(html, text));
    }

    private IFluidTemplate Parse(string templateId, string part, string source)
    {
        if (!_parser.TryParse(source, out var template, out var error))
        {
            throw new TemplateCompilationException(templateId, part, error);
        }

        return template;
    }
}
