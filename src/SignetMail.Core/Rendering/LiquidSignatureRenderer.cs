using System.Text.RegularExpressions;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Fluid;
using Fluid.Values;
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
public sealed partial class LiquidSignatureRenderer
{
    // Slovenske črke (č, š, ž …) ostanejo berljive namesto &#x10D; entitet.
    private static readonly HtmlEncoder HtmlEncoder = HtmlEncoder.Create(UnicodeRanges.All);

    private readonly FluidParser _parser = new();
    // Predlogo piše človek z vlogo urejevalca: omejimo koliko ukazov se sme izvesti in kako globoko se sme gnezditi,
    // da zanka kot {% for i in (1..999999999) %} ne more zasesti strežnika. Navaden podpis porabi nekaj deset ukazov.
    private readonly TemplateOptions _options = new() { MaxSteps = 20_000, MaxRecursion = 20 };

    private const string PhoneRegionKey = "signetmail.phoneRegion";

    public LiquidSignatureRenderer()
    {
        // {{ user.mobilePhone | phone }}            → +386 40 333 444 (privzeto mednarodno)
        // {{ user.mobilePhone | phone: "national" }} → 040 333 444
        // {{ user.mobilePhone | phone: "e164" }}     → +38640333444 (za href="tel:…")
        // Drugi argument je država, če se razlikuje od privzete na organizaciji: | phone: "national", "AT"
        _options.Filters.AddFilter("phone", PhoneFilter);
    }

    private static ValueTask<FluidValue> PhoneFilter(FluidValue input, FilterArguments arguments, TemplateContext context)
    {
        var style = PhoneFormatter.ParseStyle(arguments.At(0).ToStringValue());
        var region = arguments.At(1).ToStringValue();

        if (string.IsNullOrWhiteSpace(region) && context.AmbientValues.TryGetValue(PhoneRegionKey, out var ambient))
        {
            region = ambient as string;
        }

        var formatted = PhoneFormatter.Format(input.ToStringValue(), style, region);

        // Prazno polje ostane nil, da {% if user.mobilePhone %} deluje enako kot brez filtra.
        return new ValueTask<FluidValue>(formatted.Length == 0 ? NilValue.Instance : new StringValue(formatted));
    }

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

        // Privzeta država za filter phone; brez nje se preoblikujejo samo številke, ki se že začnejo s +.
        if (organization is not null
            && organization.TryGetValue(PhoneFormatter.RegionField, out var phoneRegion)
            && !string.IsNullOrWhiteSpace(phoneRegion))
        {
            context.AmbientValues[PhoneRegionKey] = phoneRegion.Trim();
        }

        var (htmlTemplate, textTemplate) = kind == SignatureKind.Reply
            ? (template.ReplyHtml, template.ReplyText)
            : (template.NewHtml, template.NewText);

        // Pravila iz <style> se prenesejo v atribute style (odjemalci blokov <style> v podpisu običajno ne upoštevajo).
        string html;
        string text;
        try
        {
            html = CssInliner.Inline((await htmlTemplate.RenderAsync(context, HtmlEncoder)).Trim());
            text = (await textTemplate.RenderAsync(context, NullEncoder.Default)).Trim();
        }
        catch (InvalidOperationException ex)
        {
            // Presežena omejitev ukazov ali gnezdenja (glej _options).
            throw new TemplateCompilationException(template.Id, "izris", ex.Message);
        }

        return new RenderedSignature(template.Id, kind, html, text, SignatureHasher.Compute(html, text));
    }

    // Razpon (1..N) Fluid zgradi kot tabelo v pomnilniku, še preden velja omejitev ukazov — (1..2000000000) bi zrušil strežnik.
    // Podpisi razponov ne potrebujejo, zato jih v oznakah {% %} in {{ }} ne dovolimo.
    [GeneratedRegex(@"\{[{%]-?[^}%]*\.\.[^}%]*[}%]\}", RegexOptions.CultureInvariant)]
    private static partial Regex RangePattern();

    private IFluidTemplate Parse(string templateId, string part, string source)
    {
        if (RangePattern().IsMatch(source))
        {
            throw new TemplateCompilationException(templateId, part, "razponi (a..b) v predlogah niso dovoljeni.");
        }

        if (!_parser.TryParse(source, out var template, out var error))
        {
            throw new TemplateCompilationException(templateId, part, error);
        }

        return template;
    }
}
