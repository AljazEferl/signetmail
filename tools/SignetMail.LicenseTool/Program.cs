// Orodje za izdajo licenc (samo za izdajatelja produkta). Zasebni ključ naj ostane izven strežnika in izven gita.
//
//   keygen  --out <mapa>                                   ustvari par ključev (private.key + public.key)
//   issue   --private <datoteka> --customer <ime> --kind trial|paid|internal [--users N] [--days N | --until yyyy-MM-dd] [--out datoteka]
//   inspect --public <base64 ali datoteka> <licenca ali datoteka>   preveri in izpiše vsebino
using System.Globalization;
using SignetMail.Core.Licensing;

return Run(args);

static int Run(string[] args)
{
    if (args.Length == 0 || args[0] is "-h" or "--help")
    {
        Console.WriteLine(Texts.Usage);
        return args.Length == 0 ? 1 : 0;
    }

    var options = ParseOptions(args.Skip(1).ToArray(), out var positional);
    try
    {
        return args[0] switch
        {
            "keygen" => KeyGen(options),
            "issue" => Issue(options),
            "inspect" => Inspect(options, positional),
            _ => Fail($"Unknown command '{args[0]}'.\n{Texts.Usage}"),
        };
    }
    catch (Exception ex) when (ex is IOException or FormatException or ArgumentException or UnauthorizedAccessException)
    {
        return Fail(ex.Message);
    }
}

static int KeyGen(Dictionary<string, string> options)
{
    var dir = options.GetValueOrDefault("out") ?? ".";
    Directory.CreateDirectory(dir);
    var privatePath = Path.Combine(dir, "license-private.key");
    var publicPath = Path.Combine(dir, "license-public.key");
    if (File.Exists(privatePath))
    {
        return Fail($"{privatePath} already exists. Refusing to overwrite an issuer key.");
    }

    using var key = LicenseCodec.GenerateKey();
    File.WriteAllText(privatePath, LicenseCodec.ExportPrivateKey(key));
    if (!OperatingSystem.IsWindows())
    {
        File.SetUnixFileMode(privatePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    var publicKey = LicenseCodec.ExportPublicKey(key);
    File.WriteAllText(publicPath, publicKey);
    Console.WriteLine($"Private key: {privatePath}   (KEEP SECRET: password manager + offline backup, never git, never chat)");
    Console.WriteLine($"Public key:  {publicPath}");
    Console.WriteLine();
    Console.WriteLine("Public key (safe to share; goes into LicenseKeys.IssuerPublicKey):");
    Console.WriteLine(publicKey);
    return 0;
}

static int Issue(Dictionary<string, string> options)
{
    if (!options.TryGetValue("private", out var privatePath) || !options.TryGetValue("customer", out var customer))
    {
        return Fail("issue needs --private <file> and --customer <name>.");
    }

    var kind = Enum.Parse<LicenseKind>(options.GetValueOrDefault("kind") ?? "paid", ignoreCase: true);
    var users = int.Parse(options.GetValueOrDefault("users") ?? "0", CultureInfo.InvariantCulture);
    DateTimeOffset? expires = options.TryGetValue("until", out var until)
        ? DateTimeOffset.Parse(until, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal).AddDays(1).AddTicks(-1)
        : options.TryGetValue("days", out var days) ? DateTimeOffset.UtcNow.AddDays(int.Parse(days, CultureInfo.InvariantCulture)) : null;

    if (kind != LicenseKind.Internal && expires is null)
    {
        return Fail("trial and paid licenses need an expiry: --days N or --until yyyy-MM-dd.");
    }

    using var key = LicenseCodec.ImportPrivateKey(File.ReadAllText(privatePath));
    var claims = new LicenseClaims { Customer = customer, Kind = kind, MaxUsers = users, ExpiresUtc = kind == LicenseKind.Internal ? null : expires };
    var license = LicenseCodec.Sign(claims, key);

    if (options.TryGetValue("out", out var outPath))
    {
        File.WriteAllText(outPath, license);
        Console.WriteLine($"License written to {outPath}");
    }
    else
    {
        Console.WriteLine(license);
    }

    Console.Error.WriteLine(Describe(claims));
    return 0;
}

static int Inspect(Dictionary<string, string> options, List<string> positional)
{
    if (!options.TryGetValue("public", out var publicKey) || positional.Count != 1)
    {
        return Fail("inspect needs --public <key or file> and the license (text or file).");
    }

    publicKey = File.Exists(publicKey) ? File.ReadAllText(publicKey) : publicKey;
    var license = File.Exists(positional[0]) ? File.ReadAllText(positional[0]) : positional[0];
    if (!LicenseCodec.TryVerify(license, publicKey, out var claims))
    {
        return Fail("INVALID: wrong signature, wrong key or corrupted license.");
    }

    Console.WriteLine("VALID");
    Console.WriteLine(Describe(claims));
    return 0;
}

static string Describe(LicenseClaims c) =>
    $"{c.Kind} license {c.Id}: customer '{c.Customer}', users {(c.MaxUsers == 0 ? "unlimited" : c.MaxUsers)}, " +
    $"expires {(c.ExpiresUtc is { } e ? e.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture) : "never")}, issued {c.IssuedUtc:yyyy-MM-dd}";

static Dictionary<string, string> ParseOptions(string[] args, out List<string> positional)
{
    var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    positional = [];
    for (var i = 0; i < args.Length; i++)
    {
        if (args[i].StartsWith("--", StringComparison.Ordinal))
        {
            options[args[i][2..]] = i + 1 < args.Length ? args[++i] : throw new ArgumentException($"Option {args[i]} needs a value.");
        }
        else
        {
            positional.Add(args[i]);
        }
    }

    return options;
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}

static class Texts
{
    public const string Usage = """
        SignetMail license tool

          keygen  --out <folder>
          issue   --private <file> --customer <name> --kind trial|paid|internal [--users N] [--days N | --until yyyy-MM-dd] [--out <file>]
          inspect --public <key or file> <license text or file>
        """;
}
