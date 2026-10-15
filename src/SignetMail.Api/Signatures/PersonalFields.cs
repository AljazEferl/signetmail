using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Data;
using SignetMail.Api.Tenancy;
using SignetMail.Api.Users;

namespace SignetMail.Api.Signatures;

public sealed record PersonalFieldDefinition(string Key, string Label);

public sealed record MyFieldDto(string Key, string Label, string? Value);

public sealed record MyFieldsInput(Dictionary<string, string?>? Values);

/// <summary>
/// Polja, ki jih uporabnik uredi sam (npr. osebni LinkedIn, zaimki, drugi telefon): lastnik določi, katera so na voljo,
/// uporabnik jih izpolni v add-inu, predloga pa jih uporabi kot <c>{{ user.my.&lt;ključ&gt; }}</c>.
/// Vrednosti so v pomnilniku (po najemniku), ker se berejo ob vsakem izrisu podpisa.
/// </summary>
public sealed partial class PersonalFields(IServiceScopeFactory scopes, TenantContext tenants)
{
    public const int MaxFields = 10;
    public const int MaxValueLength = 200;
    private const string Setting = "fields.personal";

    private sealed record TenantData(IReadOnlyList<PersonalFieldDefinition> Definitions, Dictionary<string, Dictionary<string, string>> Values);

    private readonly ConcurrentDictionary<Guid, TenantData> _cache = new();

    [GeneratedRegex("^[a-z][a-zA-Z0-9]{0,30}$")]
    public static partial Regex KeyPattern();

    private static string SettingKey(Guid tenant) => $"{tenant}:{Setting}";

    public async Task<IReadOnlyList<PersonalFieldDefinition>> DefinitionsAsync(CancellationToken ct) => (await LoadAsync(ct)).Definitions;

    public async Task<IReadOnlyDictionary<string, string>> ValuesForAsync(string upn, CancellationToken ct)
    {
        var data = await LoadAsync(ct);
        if (data.Definitions.Count == 0) return new Dictionary<string, string>();
        return data.Values.TryGetValue(upn.Trim().ToLowerInvariant(), out var values) ? values : new Dictionary<string, string>();
    }

    public void Invalidate() => _cache.TryRemove(tenants.CurrentId, out _);

    private async Task<TenantData> LoadAsync(CancellationToken ct)
    {
        var tenant = tenants.CurrentId;
        if (_cache.TryGetValue(tenant, out var cached)) return cached;

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
        var definitions = await ReadDefinitionsAsync(db, tenant, ct);
        var values = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        if (definitions.Count > 0)
        {
            var keys = definitions.Select(d => d.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var row in await db.PersonalFields.AsNoTracking().ToListAsync(ct))
            {
                if (!keys.Contains(row.Key)) continue;
                if (!values.TryGetValue(row.Upn, out var mine)) values[row.Upn] = mine = new Dictionary<string, string>(StringComparer.Ordinal);
                mine[row.Key] = row.Value;
            }
        }

        var data = new TenantData(definitions, values);
        _cache[tenant] = data;
        return data;
    }

    public static async Task<List<PersonalFieldDefinition>> ReadDefinitionsAsync(SignetMailDbContext db, Guid tenant, CancellationToken ct)
    {
        var key = SettingKey(tenant);
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key, ct);
        if (row is null) return [];
        try
        {
            return JsonSerializer.Deserialize<List<PersonalFieldDefinition>>(row.Value, JsonSerializerOptions.Web) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Shrani definicije (lastnik). Vrne napako ali null.</summary>
    public async Task<string?> SaveDefinitionsAsync(SignetMailDbContext db, IReadOnlyList<PersonalFieldDefinition> definitions, CancellationToken ct)
    {
        if (definitions.Count > MaxFields) return $"Največ {MaxFields} polj.";
        var clean = new List<PersonalFieldDefinition>();
        foreach (var d in definitions)
        {
            var label = d.Label?.Trim() ?? "";
            if (!KeyPattern().IsMatch(d.Key ?? "")) return $"Ključ '{d.Key}' ni veljaven (npr. linkedin, pronouns, phone2).";
            if (label.Length is 0 or > 60) return $"Polje '{d.Key}' potrebuje ime (do 60 znakov).";
            if (clean.Any(c => c.Key == d.Key)) return $"Ključ '{d.Key}' se ponovi.";
            clean.Add(new PersonalFieldDefinition(d.Key!, label));
        }

        var key = SettingKey(tenants.CurrentId);
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, ct);
        var json = JsonSerializer.Serialize(clean, JsonSerializerOptions.Web);
        if (row is null) db.Settings.Add(new AppSetting { Key = key, Value = json });
        else row.Value = json;
        await db.SaveChangesAsync(ct);
        Invalidate();
        return null;
    }

    /// <summary>Uporabnik shrani svoje vrednosti; prazna vrednost polje izbriše.</summary>
    public async Task<string?> SaveValuesAsync(SignetMailDbContext db, string upn, IReadOnlyDictionary<string, string?> input, CancellationToken ct)
    {
        var definitions = await ReadDefinitionsAsync(db, tenants.CurrentId, ct);
        var allowed = definitions.Select(d => d.Key).ToHashSet(StringComparer.Ordinal);
        var who = upn.Trim().ToLowerInvariant();
        foreach (var (key, raw) in input)
        {
            if (!allowed.Contains(key)) return $"Polje '{key}' ni na voljo.";
            var value = raw?.Trim() ?? "";
            if (value.Length > MaxValueLength) return $"Vrednost polja '{key}' je predolga (največ {MaxValueLength} znakov).";

            var row = await db.PersonalFields.FirstOrDefaultAsync(p => p.Upn == who && p.Key == key, ct);
            if (value.Length == 0)
            {
                if (row is not null) db.PersonalFields.Remove(row);
            }
            else if (row is null)
            {
                db.PersonalFields.Add(new PersonalFieldValue { Upn = who, Key = key, Value = value });
            }
            else
            {
                row.Value = value;
            }
        }

        await db.SaveChangesAsync(ct);
        Invalidate();
        return null;
    }

    public static void Map(RouteGroupBuilder api)
    {
        // Add-in: polja, ki jih prijavljeni uporabnik lahko uredi, in njegove vrednosti.
        api.MapGet("/me/fields", async (HttpContext http, UserResolver resolver, PersonalFields fields, CancellationToken ct) =>
        {
            var user = resolver.Resolve(http.User);
            if (user is null) return Results.Problem("Prijavljenega uporabnika ni v imeniku.", statusCode: StatusCodes.Status404NotFound);
            var values = await fields.ValuesForAsync(user.UserPrincipalName, ct);
            var definitions = await fields.DefinitionsAsync(ct);
            return Results.Ok(definitions.Select(d => new MyFieldDto(d.Key, d.Label, values.GetValueOrDefault(d.Key))));
        });

        api.MapPut("/me/fields", async (MyFieldsInput input, HttpContext http, UserResolver resolver, PersonalFields fields, SignetMailDbContext db, CancellationToken ct) =>
        {
            var user = resolver.Resolve(http.User);
            if (user is null) return Results.Problem("Prijavljenega uporabnika ni v imeniku.", statusCode: StatusCodes.Status404NotFound);
            var error = await fields.SaveValuesAsync(db, user.UserPrincipalName, input.Values ?? new Dictionary<string, string?>(), ct);
            return error is null ? Results.NoContent() : Results.Problem(error, statusCode: StatusCodes.Status400BadRequest);
        });
    }
}
