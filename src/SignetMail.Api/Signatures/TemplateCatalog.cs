using Microsoft.Extensions.Options;
using SignetMail.Core.Models;
using SignetMail.Core.Rendering;

namespace SignetMail.Api.Signatures;

/// <summary>
/// Naloži in prevede vse predloge ob zagonu. Vsaka predloga je svoja mapa:
/// <code>
/// templates/
///   default/
///     new.html.liquid    (obvezno)
///     new.txt.liquid     (obvezno)
///     reply.html.liquid  (neobvezno, sicer new)
///     reply.txt.liquid   (neobvezno, sicer new)
/// </code>
/// Napaka v predlogi ustavi zagon — bolje kot tiho pokvarjeni podpisi v produkciji.
/// Od uvedbe portala se predloge iz mape uporabijo samo za začetno polnjenje prazne baze.
/// </summary>
public sealed class TemplateCatalog
{
    private readonly Dictionary<string, CompiledSignatureTemplate> _templates;
    private readonly List<SignatureTemplateSource> _sources;

    public TemplateCatalog(LiquidSignatureRenderer renderer, IOptions<SignetMailOptions> options, IHostEnvironment environment)
    {
        var root = Path.Combine(environment.ContentRootPath, options.Value.TemplatesPath);
        if (!System.IO.Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"Mapa s predlogami ne obstaja: {root}");
        }

        _templates = new Dictionary<string, CompiledSignatureTemplate>(StringComparer.OrdinalIgnoreCase);
        _sources = [];
        foreach (var dir in System.IO.Directory.EnumerateDirectories(root))
        {
            var source = new SignatureTemplateSource
            {
                Id = Path.GetFileName(dir),
                NewHtml = File.ReadAllText(Path.Combine(dir, "new.html.liquid")),
                NewText = File.ReadAllText(Path.Combine(dir, "new.txt.liquid")),
                ReplyHtml = ReadOptional(Path.Combine(dir, "reply.html.liquid")),
                ReplyText = ReadOptional(Path.Combine(dir, "reply.txt.liquid")),
            };
            _templates[source.Id] = renderer.Compile(source);
            _sources.Add(source);
        }
    }

    public IReadOnlyCollection<string> TemplateIds => _templates.Keys;

    /// <summary>Izvorna besedila predlog iz mape — za začetno polnjenje baze.</summary>
    public IReadOnlyList<SignatureTemplateSource> Sources => _sources;

    public CompiledSignatureTemplate? Get(string id) => _templates.GetValueOrDefault(id);

    private static string? ReadOptional(string path) => File.Exists(path) ? File.ReadAllText(path) : null;
}
