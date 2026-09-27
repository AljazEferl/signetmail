using System.Text.Json.Serialization;

namespace SignetMail.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter<SignatureKind>))]
public enum SignatureKind
{
    /// <summary>Polni podpis za nov mail.</summary>
    New,

    /// <summary>Kratek podpis za odgovor ali posredovanje.</summary>
    Reply,
}

/// <summary>Izvorna besedila ene predloge (Liquid).</summary>
public sealed record SignatureTemplateSource
{
    public required string Id { get; init; }
    public required string NewHtml { get; init; }
    public required string NewText { get; init; }

    /// <summary>Če manjka, se uporabi <see cref="NewHtml"/>.</summary>
    public string? ReplyHtml { get; init; }

    /// <summary>Če manjka, se uporabi <see cref="NewText"/>.</summary>
    public string? ReplyText { get; init; }
}

/// <summary>Končni podpis za enega uporabnika.</summary>
/// <param name="Hash">Kratek SHA-256 odtis vsebine; agent po njem ve, ali mora prepisati datoteke.</param>
public sealed record RenderedSignature(
    string TemplateId,
    SignatureKind Kind,
    string Html,
    string Text,
    string Hash);
