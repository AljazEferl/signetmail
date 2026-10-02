using System.Collections.Frozen;
using SignetMail.Core.Models;

namespace SignetMail.Api.Users;

/// <summary>
/// V pomnilniku predpomnjen imenik uporabnikov. Sinhronizacija zamenja celoten
/// posnetek naenkrat (atomarno), zato bralci nikoli ne vidijo pol posodobljenega stanja.
/// </summary>
public sealed class UserDirectory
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
