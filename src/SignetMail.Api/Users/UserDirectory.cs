using System.Collections.Frozen;
using System.Collections.Concurrent;
using SignetMail.Api.Tenancy;
using SignetMail.Core.Models;

namespace SignetMail.Api.Users;

/// <summary>
/// V pomnilniku predpomnjen imenik uporabnikov enega najemnika. Sinhronizacija zamenja celoten
/// posnetek naenkrat (atomarno), zato bralci nikoli ne vidijo pol posodobljenega stanja.
/// </summary>
public sealed class TenantDirectory
{
    private Snapshot _snapshot = Snapshot.Empty;

    public int Count => _snapshot.ById.Count;

    /// <summary>Vsi uporabniki trenutnega posnetka, urejeni po imenu.</summary>
    public IReadOnlyList<UserProfile> All =>
        [.. _snapshot.ById.Values.OrderBy(u => u.DisplayName, StringComparer.CurrentCulture)];
    public DateTimeOffset? LastSyncUtc { get; private set; }
    public string? LastError { get; private set; }

    /// <summary>Skupine za izbirnik v portalu (prazno, če vir skupin ni na voljo).</summary>
    public IReadOnlyList<DirectoryGroup> Groups => Volatile.Read(ref _groups);

    /// <summary>Napaka zadnjega branja skupin (npr. manjkajoča pravica Group.Read.All); null = v redu.</summary>
    public string? GroupsError { get; private set; }

    private IReadOnlyList<DirectoryGroup> _groups = [];
    private IReadOnlyDictionary<string, IReadOnlyList<string>> _memberships = new Dictionary<string, IReadOnlyList<string>>();

    public UserProfile? FindById(string id) => _snapshot.ById.GetValueOrDefault(id);
    public UserProfile? FindByUpn(string upn) => _snapshot.ByUpn.GetValueOrDefault(upn);
    public UserProfile? FindBySamAccountName(string sam) => _snapshot.BySam.GetValueOrDefault(sam);

    public void SetGroups(IReadOnlyList<DirectoryGroup> groups, string? error = null)
    {
        Volatile.Write(ref _groups, groups);
        GroupsError = error;
    }

    /// <summary>Zapomni si članstvo (skupina → člani po object id ali UPN) in ga vpiše uporabnikom v trenutnem posnetku.</summary>
    public void ApplyMemberships(IReadOnlyDictionary<string, IReadOnlyList<string>> membersByGroup)
    {
        _memberships = membersByGroup;
        Replace(_snapshot.ById.Values, LastSyncUtc ?? DateTimeOffset.UtcNow, keepSyncState: true);
    }

    public void Replace(IEnumerable<UserProfile> users, DateTimeOffset syncedAt) => Replace(users, syncedAt, keepSyncState: false);

    private void Replace(IEnumerable<UserProfile> users, DateTimeOffset syncedAt, bool keepSyncState)
    {
        var groupsOf = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (group, members) in _memberships)
        {
            foreach (var member in members)
            {
                if (!groupsOf.TryGetValue(member, out var memberGroups))
                {
                    groupsOf[member] = memberGroups = [];
                }

                memberGroups.Add(group);
            }
        }

        var list = users.Select(u =>
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (groupsOf.TryGetValue(u.Id, out var byId)) ids.UnionWith(byId);
            if (groupsOf.TryGetValue(u.UserPrincipalName, out var byUpn)) ids.UnionWith(byUpn);
            return u with { GroupIds = [.. ids] };
        }).ToList();
        Volatile.Write(ref _snapshot, new Snapshot(
            list.DistinctBy(u => u.Id, StringComparer.OrdinalIgnoreCase)
                .ToFrozenDictionary(u => u.Id, StringComparer.OrdinalIgnoreCase),
            list.DistinctBy(u => u.UserPrincipalName, StringComparer.OrdinalIgnoreCase)
                .ToFrozenDictionary(u => u.UserPrincipalName, StringComparer.OrdinalIgnoreCase),
            list.Where(u => !string.IsNullOrWhiteSpace(u.SamAccountName))
                .DistinctBy(u => u.SamAccountName!, StringComparer.OrdinalIgnoreCase)
                .ToFrozenDictionary(u => u.SamAccountName!, StringComparer.OrdinalIgnoreCase)));

        if (!keepSyncState)
        {
            LastSyncUtc = syncedAt;
            LastError = null;
        }
    }

    public void ReportError(string error) => LastError = error;

    private sealed record Snapshot(
        FrozenDictionary<string, UserProfile> ById,
        FrozenDictionary<string, UserProfile> ByUpn,
        FrozenDictionary<string, UserProfile> BySam)
    {
        public static readonly Snapshot Empty = new(
            FrozenDictionary<string, UserProfile>.Empty,
            FrozenDictionary<string, UserProfile>.Empty,
            FrozenDictionary<string, UserProfile>.Empty);
    }
}

/// <summary>
/// Imeniki uporabnikov vseh najemnikov. Metode delujejo na imeniku TRENUTNEGA najemnika (<see cref="TenantContext"/>),
/// zato klicatelji (portal, API za podpis, MCP) ostanejo enaki kot v enonajemniškem sistemu; sinhronizacija izbere najemnika z <see cref="TenantContext.Use"/>.
/// </summary>
public sealed class UserDirectory(TenantContext tenants)
{
    private readonly ConcurrentDictionary<Guid, TenantDirectory> _byTenant = new();

    /// <summary>Imenik določenega najemnika (ustvari se ob prvi uporabi).</summary>
    public TenantDirectory For(Guid tenantId) => _byTenant.GetOrAdd(tenantId, _ => new TenantDirectory());

    /// <summary>Odstrani imenik najemnika iz pomnilnika (ob izbrisu stranke).</summary>
    public void Forget(Guid tenantId) => _byTenant.TryRemove(tenantId, out _);

    private TenantDirectory Current => For(tenants.CurrentId);

    public int Count => Current.Count;
    public IReadOnlyList<UserProfile> All => Current.All;
    public DateTimeOffset? LastSyncUtc => Current.LastSyncUtc;
    public string? LastError => Current.LastError;
    public IReadOnlyList<DirectoryGroup> Groups => Current.Groups;
    public string? GroupsError => Current.GroupsError;

    public UserProfile? FindById(string id) => Current.FindById(id);
    public UserProfile? FindByUpn(string upn) => Current.FindByUpn(upn);
    public UserProfile? FindBySamAccountName(string sam) => Current.FindBySamAccountName(sam);
    public void SetGroups(IReadOnlyList<DirectoryGroup> groups, string? error = null) => Current.SetGroups(groups, error);
    public void ApplyMemberships(IReadOnlyDictionary<string, IReadOnlyList<string>> membersByGroup) => Current.ApplyMemberships(membersByGroup);
    public void Replace(IEnumerable<UserProfile> users, DateTimeOffset syncedAt) => Current.Replace(users, syncedAt);
    public void ReportError(string error) => Current.ReportError(error);
}
