using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api.Data;
using SignetMail.Api.Tenancy;
using SignetMail.Api.Users;
using SignetMail.Core.Models;
using SignetMail.Core.Rendering;

namespace SignetMail.Api.Signatures;

/// <summary>
/// Javne povezave na vizitke (.vcf) za <c>{{ user.vcardUrl }}</c>. Naslov vsebuje UPN in podpis HMAC s ključem
/// najemnika, zato ga ni mogoče uganiti za druge osebe; vizitka vsebuje samo podatke, ki so že v podpisu.
/// </summary>
public sealed class VcardLinks(IServiceScopeFactory scopes, TenantContext tenants)
{
    public const string RoutePrefix = "/vcard/";
    private const string KeySetting = "vcard.key";
    private readonly ConcurrentDictionary<Guid, byte[]> _keys = new();

    public async Task<string> UrlAsync(string publicBaseUrl, UserProfile user, CancellationToken ct)
    {
        var tenant = tenants.CurrentId;
        var upn = user.UserPrincipalName.Trim().ToLowerInvariant();
        var signature = Sign(await KeyAsync(tenant, ct), tenant, upn);
        return $"{publicBaseUrl.TrimEnd('/')}{RoutePrefix}{tenant:N}/{Uri.EscapeDataString(upn)}/{signature}.vcf";
    }

    public async Task<bool> VerifyAsync(Guid tenant, string upn, string signature, CancellationToken ct)
    {
        var expected = Sign(await KeyAsync(tenant, ct), tenant, upn.Trim().ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signature));
    }

    private static string Sign(byte[] key, Guid tenant, string upn) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{tenant:N}:{upn}")))[..24];

    private async Task<byte[]> KeyAsync(Guid tenant, CancellationToken ct)
    {
        if (_keys.TryGetValue(tenant, out var cached)) return cached;
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
        var name = $"{tenant}:{KeySetting}";
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == name, ct);
        if (row is null)
        {
            row = new AppSetting { Key = name, Value = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) };
            db.Settings.Add(row);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Hkrati ga je ustvaril drug zahtevek: preberemo shranjenega.
                db.ChangeTracker.Clear();
                row = await db.Settings.FirstAsync(s => s.Key == name, ct);
            }
        }

        return _keys.GetOrAdd(tenant, Convert.FromHexString(row.Value));
    }

    public static void Map(WebApplication app)
    {
        // Javno, brez prijave: prejemnik klikne "Dodaj v stike" v podpisu.
        app.MapGet(RoutePrefix + "{tenant:guid}/{upn}/{file}", async (Guid tenant, string upn, string file, HttpContext http,
            VcardLinks links, UserDirectory directory, SignatureConfigCache cache, TimeProvider time) =>
        {
            if (!file.EndsWith(".vcf", StringComparison.OrdinalIgnoreCase)) return Results.NotFound();
            var signature = file[..^4];
            if (signature.Length != 24 || !await links.VerifyAsync(tenant, upn, signature, http.RequestAborted)) return Results.NotFound();

            using var scope = links.UseTenant(tenant);
            var user = directory.For(tenant).FindByUpn(upn);
            if (user is null) return Results.NotFound();

            var snapshot = await cache.GetAsync(http.RequestAborted);
            var selection = SignatureService.Select(snapshot, user, time.GetUtcNow());
            var organization = snapshot.OrganizationFields.GetValueOrDefault(selection?.OrganizationId ?? snapshot.RootOrganizationSlug);
            var name = new string((user.DisplayName.Length > 0 ? user.DisplayName : "contact").Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '.').ToArray()).Trim();
            http.Response.Headers.XContentTypeOptions = "nosniff";
            http.Response.Headers.CacheControl = "private, max-age=3600";
            return Results.File(Encoding.UTF8.GetBytes(VcardWriter.Write(user, organization)), "text/vcard; charset=utf-8", $"{(name.Length > 0 ? name : "contact")}.vcf");
        }).AllowAnonymous();
    }

    private IDisposable UseTenant(Guid tenant) => tenants.Use(tenant);
}
