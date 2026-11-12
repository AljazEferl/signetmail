using System.Collections.Concurrent;

namespace SignetMail.Api.Users;

/// <summary>
/// Omeji, kako pogosto lahko skrbnik ročno sproži sinhronizacijo imenika.
/// Šteje samo ročne klice, zato redna sinhronizacija v ozadju gumba ne blokira.
/// </summary>
public sealed class ManualSyncThrottle(TimeProvider time)
{
    /// <summary>Najmanjši razmik med dvema ročnima sinhronizacijama istega najemnika.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _last = new();

    /// <summary>Dovoli klic in si ga zapomni, ali pove, čez koliko časa je dovoljen naslednji.</summary>
    public bool TryEnter(Guid tenantId, out TimeSpan retryAfter)
    {
        var now = time.GetUtcNow();
        if (_last.TryGetValue(tenantId, out var last) && now - last < Window)
        {
            retryAfter = Window - (now - last);
            return false;
        }

        _last[tenantId] = now;
        retryAfter = TimeSpan.Zero;
        return true;
    }
}
