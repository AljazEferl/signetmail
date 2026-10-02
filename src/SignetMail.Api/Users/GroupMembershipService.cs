using SignetMail.Api.Portal;
using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Data;

namespace SignetMail.Api.Users;

/// <summary>
/// Skrbi, da imajo uporabniki v imeniku izpolnjeno članstvo v skupinah, ki jih uporabljajo pravila ali kampanje.
/// Kliče se ob sinhronizaciji imenika in takoj po shranjevanju pravila/kampanje s skupinami,
/// da sprememba deluje takoj in ne šele ob naslednji urni sinhronizaciji.
/// </summary>
public sealed partial class GroupMembershipService(
    IGroupSource source,
    UserDirectory directory,
    IServiceScopeFactory scopes,
    ILogger<GroupMembershipService> logger)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            try
            {
                directory.SetGroups(await source.ListGroupsAsync(cancellationToken));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Seznam skupin je samo za izbirnik; pravila z že znanimi skupinami delujejo naprej.
                directory.SetGroups(directory.Groups, ex.Message);
                LogGroupsFailed(ex);
            }

            var needed = await ReferencedGroupsAsync(cancellationToken);
            try
            {
                directory.ApplyMemberships(needed.Count == 0
                    ? new Dictionary<string, IReadOnlyList<string>>()
                    : await source.LoadMembershipsAsync(needed, cancellationToken));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Ob napaki ostane prejšnje članstvo.
                directory.SetGroups(directory.Groups, ex.Message);
                LogMembershipFailed(ex);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<IReadOnlyCollection<string>> ReferencedGroupsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
        var json = await db.Rules.AsNoTracking().Select(r => r.GroupsJson)
            .Concat(db.Campaigns.AsNoTracking().Select(c => c.GroupsJson))
            .ToListAsync(cancellationToken);
        return [.. json.SelectMany(j => Audience.ReadGroups(j)).Select(g => g.Id).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Seznama skupin ni mogoče prebrati")]
    private partial void LogGroupsFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Članstva v skupinah ni mogoče prebrati")]
    private partial void LogMembershipFailed(Exception exception);
}
