using System.Buffers.Binary;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace SignetMail.Api.Portal;

/// <summary>
/// Slike za brezplačni generator podpisov na predstavitveni strani (fotografija, logotip, pasica).
/// Brez prijave, zato strogo omejeno: privzeto izklopljeno, samo PNG in JPEG do <see cref="MaxBytes"/>,
/// največ <see cref="MaxSide"/> px, omejeno število nalaganj na naslov in skupna kvota mape.
/// Slike so v ločeni mapi (ne v kopijah baze) in javno dostopne na <c>/g/&lt;ime&gt;</c>; ime je vsebinski hash.
/// </summary>
public static partial class GeneratorUploads
{
    public const long MaxBytes = 400 * 1024;
    public const int MaxSide = 1600;
    public const string RoutePrefix = "/g/";

    [GeneratedRegex("^[0-9a-f]{32}\\.(png|jpg)$")]
    private static partial Regex FileNamePattern();

    private static readonly PartitionedRateLimiter<string> PerAddress = PartitionedRateLimiter.Create<string, string>(ip =>
        RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 30,
            Window = TimeSpan.FromMinutes(10),
            QueueLimit = 0,
        }));

    private static long _usedBytes = -1;
    private static readonly object SizeLock = new();

    public static string Directory(IOptions<SignetMailOptions> options, IHostEnvironment environment)
    {
        var configured = options.Value.Generator.UploadsPath;
        var path = string.IsNullOrWhiteSpace(configured) ? "data/generator" : configured;
        return Path.IsPathRooted(path) ? path : Path.Combine(environment.ContentRootPath, path);
    }

    /// <summary>Širina in višina iz glave PNG ali JPEG; null, če glave ni mogoče prebrati.</summary>
    public static (int Width, int Height)? Dimensions(ReadOnlySpan<byte> data, string extension)
    {
        if (extension == "png")
        {
            // IHDR je vedno prvi kos: 8 bajtov podpisa, 4 dolžina, 4 "IHDR", nato širina in višina.
            if (data.Length < 24 || !data[12..16].SequenceEqual("IHDR"u8)) return null;
            return (BinaryPrimitives.ReadInt32BigEndian(data[16..20]), BinaryPrimitives.ReadInt32BigEndian(data[20..24]));
        }

        // JPEG: poišči označevalec SOF (0xC0–0xCF razen 0xC4, 0xC8, 0xCC) in preberi višino ter širino.
        var i = 2;
        while (i + 9 < data.Length)
        {
            if (data[i] != 0xFF) return null;
            var marker = data[i + 1];
            if (marker == 0xFF) { i++; continue; }
            var length = BinaryPrimitives.ReadUInt16BigEndian(data[(i + 2)..(i + 4)]);
            if (marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC))
            {
                return (BinaryPrimitives.ReadUInt16BigEndian(data[(i + 7)..(i + 9)]), BinaryPrimitives.ReadUInt16BigEndian(data[(i + 5)..(i + 7)]));
            }

            i += 2 + length;
        }

        return null;
    }

    private static long UsedBytes(string directory)
    {
        lock (SizeLock)
        {
            if (_usedBytes < 0)
            {
                _usedBytes = System.IO.Directory.Exists(directory)
                    ? new DirectoryInfo(directory).EnumerateFiles().Sum(f => f.Length)
                    : 0;
            }

            return _usedBytes;
        }
    }

    private static void AddUsed(long bytes)
    {
        lock (SizeLock)
        {
            if (_usedBytes >= 0) _usedBytes += bytes;
        }
    }

    private static void AddCors(HttpContext http, SignetMailOptions options)
    {
        var origin = http.Request.Headers.Origin.ToString();
        if (origin.Length > 0 && options.Generator.AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase))
        {
            http.Response.Headers.AccessControlAllowOrigin = origin;
            http.Response.Headers.AccessControlAllowMethods = "POST, OPTIONS";
            http.Response.Headers.AccessControlAllowHeaders = "Content-Type";
            http.Response.Headers.AccessControlMaxAge = "86400";
            http.Response.Headers.Vary = "Origin";
        }
    }

    public static void MapGeneratorUploads(this WebApplication app)
    {
        app.MapMethods("/api/public/generator/image", ["OPTIONS"], (HttpContext http, IOptions<SignetMailOptions> options) =>
        {
            if (!options.Value.Generator.Enabled) return Results.NotFound();
            AddCors(http, options.Value);
            return Results.NoContent();
        }).AllowAnonymous();

        app.MapPost("/api/public/generator/image", async (HttpContext http, IOptions<SignetMailOptions> options, IHostEnvironment environment, CancellationToken ct) =>
        {
            var settings = options.Value.Generator;
            if (!settings.Enabled) return Results.NotFound();
            AddCors(http, options.Value);

            var ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            using var lease = PerAddress.AttemptAcquire(ip);
            if (!lease.IsAcquired)
            {
                return Results.Problem("Too many uploads. Try again in a few minutes.", statusCode: StatusCodes.Status429TooManyRequests);
            }

            if (http.Request.ContentType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) != true)
            {
                return Results.Problem("Send a PNG or JPEG image.", statusCode: StatusCodes.Status415UnsupportedMediaType);
            }

            if (http.Request.ContentLength > MaxBytes)
            {
                return Results.Problem("The image is too large (max 400 KB).", statusCode: StatusCodes.Status413PayloadTooLarge);
            }

            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await http.Request.Body.ReadAsync(chunk, ct)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > MaxBytes)
                {
                    return Results.Problem("The image is too large (max 400 KB).", statusCode: StatusCodes.Status413PayloadTooLarge);
                }
            }

            var data = buffer.ToArray();
            var kind = LogoUploads.Detect(data);
            if (kind is not { Extension: "png" or "jpg" })
            {
                return Results.Problem("Only PNG and JPEG are supported.", statusCode: StatusCodes.Status415UnsupportedMediaType);
            }

            if (Dimensions(data, kind.Value.Extension) is not { } size || size.Width < 1 || size.Height < 1 || size.Width > MaxSide || size.Height > MaxSide)
            {
                return Results.Problem($"The image must be at most {MaxSide}×{MaxSide} px.", statusCode: StatusCodes.Status400BadRequest);
            }

            var directory = Directory(options, environment);
            if (UsedBytes(directory) + data.Length > settings.MaxTotalMegabytes * 1024L * 1024L)
            {
                return Results.Problem("Image storage is full. Use a link to an image on your own website.", statusCode: StatusCodes.Status507InsufficientStorage);
            }

            var existed = File.Exists(Path.Combine(directory, LogoUploads.FileNameFor(data, kind.Value.Extension)));
            var name = await LogoUploads.SaveAsync(directory, data, kind.Value.Extension, ct);
            if (!existed) AddUsed(data.Length);

            var url = $"{Addin.AddinEndpoints.PublicBaseUrl(http, options.Value)}{RoutePrefix}{name}";
            return Results.Ok(new { url });
        }).AllowAnonymous().DisableAntiforgery();

        // Javno: sliko v podpisu naloži prejemnik pošte. Ime je hash, vsebina se ne spremeni.
        app.MapGet($"{RoutePrefix}{{name}}", (string name, HttpContext http, IOptions<SignetMailOptions> options, IHostEnvironment environment) =>
        {
            if (!FileNamePattern().IsMatch(name)) return Results.NotFound();
            var path = Path.Combine(Directory(options, environment), name);
            if (!File.Exists(path)) return Results.NotFound();

            http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(path, LogoUploads.ContentTypeFor(name));
        }).AllowAnonymous();
    }
}
