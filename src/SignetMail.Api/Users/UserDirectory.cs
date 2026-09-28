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

    public UserProfile? FindById(string id) => _snapshot.ById.GetValueOrDefault(id);
    public UserProfile? FindByUpn(string upn) => _snapshot.ByUpn.GetValueOrDefault(upn);
    public UserProfile? FindBySamAccountName(string sam) => _snapshot.BySam.GetValueOrDefault(sam);

    public void Replace(IEnumerable<UserProfile> users, DateTimeOffset syncedAt)
    {
        var list = users.ToList();
        Volatile.Write(ref _snapshot, new Snapshot(
            list.DistinctBy(u => u.Id, StringComparer.OrdinalIgnoreCase)
                .ToFrozenDictionary(u => u.Id, StringComparer.OrdinalIgnoreCase),
            list.DistinctBy(u => u.UserPrincipalName, StringComparer.OrdinalIgnoreCase)
                .ToFrozenDictionary(u => u.UserPrincipalName, StringComparer.OrdinalIgnoreCase),
            list.Where(u => !string.IsNullOrWhiteSpace(u.SamAccountName))
                .DistinctBy(u => u.SamAccountName!, StringComparer.OrdinalIgnoreCase)
                .ToFrozenDictionary(u => u.SamAccountName!, StringComparer.OrdinalIgnoreCase)));

        LastSyncUtc = syncedAt;
        LastError = null;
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
