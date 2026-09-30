using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace SignetMail.Api.Portal;

/// <summary>
/// Logotipi organizacij: shranjeni kot datoteke (ime = vsebinski hash, zato se enaka slika ne podvaja) v mapi
/// <c>SignetMail:Portal:UploadsPath</c> in dostopni na javnem naslovu <c>/uploads/&lt;ime&gt;</c>.
/// Sprejmemo samo PNG, JPEG in GIF — SVG ne, ker ga poštni odjemalci ne prikažejo, vsebuje pa lahko skripte.
/// </summary>
public static partial class LogoUploads
{
    public const long MaxBytes = 1_048_576;
    public const string RoutePrefix = "/uploads/";

    [GeneratedRegex("^[0-9a-f]{32}\\.(png|jpg|gif)$")]
    private static partial Regex FileNamePattern();

    /// <summary>Vrsta slike iz prvih bajtov (vsebini zaupamo, ne glavi Content-Type ali imenu datoteke).</summary>
    public static (string Extension, string ContentType)? Detect(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 8 && data[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return ("png", "image/png");
        }

        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            return ("jpg", "image/jpeg");
        }

        if (data.Length >= 6 && (data[..6].SequenceEqual("GIF87a"u8) || data[..6].SequenceEqual("GIF89a"u8)))
        {
            return ("gif", "image/gif");
        }

        return null;
    }

    public static string ContentTypeFor(string fileName) => Path.GetExtension(fileName) switch
    {
        ".png" => "image/png",
        ".jpg" => "image/jpeg",
        ".gif" => "image/gif",
        _ => "application/octet-stream",
    };

    public static string Directory(IOptions<SignetMailOptions> options, IHostEnvironment environment)
    {
        var configured = options.Value.Portal.UploadsPath;
        var path = string.IsNullOrWhiteSpace(configured) ? "data/uploads" : configured;
        return Path.IsPathRooted(path) ? path : Path.Combine(environment.ContentRootPath, path);
    }

    /// <summary>Shrani sliko in vrne ime datoteke; enaka vsebina da vedno enako ime.</summary>
    public static async Task<string> SaveAsync(string directory, byte[] data, string extension, CancellationToken ct)
    {
        var name = $"{Convert.ToHexStringLower(SHA256.HashData(data))[..32]}.{extension}";
        var path = System.IO.Path.Combine(directory, name);
        System.IO.Directory.CreateDirectory(directory);
        if (!File.Exists(path))
        {
            // Najprej začasna datoteka: bralec nikoli ne vidi pol napisane slike.
            var temp = $"{path}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllBytesAsync(temp, data, ct);
            File.Move(temp, path, overwrite: true);
        }

        return name;
    }

    public static void MapUploads(this WebApplication app)
    {
        // Javno, brez prijave: logotip v podpisu naloži prejemnik pošte. Ime je hash, zato je vsebina nespremenljiva.
        app.MapGet($"{RoutePrefix}{{name}}", (string name, HttpContext http, IOptions<SignetMailOptions> options, IHostEnvironment environment) =>
        {
            if (!FileNamePattern().IsMatch(name))
            {
                return Results.NotFound();
            }

            var path = System.IO.Path.Combine(Directory(options, environment), name);
            if (!File.Exists(path))
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(path, ContentTypeFor(name));
        }).AllowAnonymous();
    }
}
