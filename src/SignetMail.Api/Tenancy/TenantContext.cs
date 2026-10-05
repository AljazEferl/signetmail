using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Data;

namespace SignetMail.Api.Tenancy;

/// <summary>
/// Kateremu najemniku (podjetju-stranki) pripada trenutna zahteva ali opravilo. Vrednost se nastavi enkrat na vhodu
/// (prijava, žeton, povezava kampanje) in teče skozi vse asinhrone klice (AsyncLocal); baza z njo samodejno filtrira podatke.
/// </summary>
/// <remarks>
/// V enonajemniškem načinu (privzeto, tudi za namestitve pri stranki) je trenutni najemnik vedno privzeti, če ni nastavljen drug.
/// V večnajemniškem načinu brez nastavljenega najemnika ni vidnega nobenega podatka (varna privzeta vrednost).
/// </remarks>
public sealed class TenantContext
{
    private readonly AsyncLocal<Guid> _current = new();

    /// <summary>Večnajemniški način: vsak najemnik ima svoje podatke, najemnik se določi po prijavi.</summary>
    public bool MultiTenant { get; set; }

    /// <summary>Privzeti najemnik (obstoječa namestitev se ob nadgradnji spremeni vanj; v SaaS je to najemnik ponudnika).</summary>
    public Guid DefaultId { get; private set; }

    public void SetDefault(Guid id) => DefaultId = id;

    /// <summary>Trenutni najemnik; <see cref="Guid.Empty"/> = nobenega.</summary>
    public Guid CurrentId
    {
        get
        {
            var value = _current.Value;
            return value != Guid.Empty ? value : MultiTenant ? Guid.Empty : DefaultId;
        }
    }

    /// <summary>Do konca asinhronega toka velja izbrani najemnik. Vrnjeni objekt vrne prejšnjo vrednost.</summary>
    public IDisposable Use(Guid tenantId)
    {
        var previous = _current.Value;
        _current.Value = tenantId;
        return new Restore(_current, previous);
    }

    private sealed class Restore(AsyncLocal<Guid> slot, Guid previous) : IDisposable
    {
        public void Dispose() => slot.Value = previous;
    }
}

/// <summary>Seznam najemnikov za opravila v ozadju in iskanje najemnika po zunanjem ID (Entra tenant, domena).</summary>
public sealed class TenantStore(IServiceScopeFactory scopes)
{
    /// <summary>Najemniki, za katere se izvajajo opravila v ozadju (aktivni, ne ustavljeni).</summary>
    public async Task<IReadOnlyList<Guid>> ActiveIdsAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
        return await db.Tenants.AsNoTracking()
            .Where(t => t.Status == TenantStatus.Active)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);
    }
}
