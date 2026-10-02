using System.Text.Json;
using Microsoft.Extensions.Options;
using Microsoft.Graph;
using Microsoft.Graph.Models;

namespace SignetMail.Api.Users;

/// <summary>Skupina iz imenika (Entra ID).</summary>
public sealed record DirectoryGroup(string Id, string DisplayName);

/// <summary>
/// Vir skupin: seznam za izbirnik v portalu in članstvo samo za skupine, ki jih uporabljajo pravila ali kampanje
/// (članstvo vseh skupin v tenantu bi bilo nepotrebno drago).
/// </summary>
public interface IGroupSource
{
    Task<IReadOnlyList<DirectoryGroup>> ListGroupsAsync(CancellationToken cancellationToken);

    /// <summary>Za vsako zahtevano skupino identifikatorji članov: object id ali UPN uporabnika.</summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LoadMembershipsAsync(IReadOnlyCollection<string> groupIds, CancellationToken cancellationToken);
}

/// <summary>Skupine iz JSON datoteke za razvoj in teste: [{ "id", "displayName", "members": ["upn", ...] }].</summary>
public sealed class SampleGroupSource(IOptions<SignetMailOptions> options, IHostEnvironment environment) : IGroupSource
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record SampleGroup(string Id, string DisplayName, List<string>? Members);

    public async Task<IReadOnlyList<DirectoryGroup>> ListGroupsAsync(CancellationToken cancellationToken) =>
        [.. (await ReadAsync(cancellationToken)).Select(g => new DirectoryGroup(g.Id, g.DisplayName))];

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LoadMembershipsAsync(IReadOnlyCollection<string> groupIds, CancellationToken cancellationToken)
    {
        var wanted = groupIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return (await ReadAsync(cancellationToken))
            .Where(g => wanted.Contains(g.Id))
            .ToDictionary(g => g.Id, g => (IReadOnlyList<string>)(g.Members ?? []), StringComparer.OrdinalIgnoreCase);
    }

    private async Task<List<SampleGroup>> ReadAsync(CancellationToken cancellationToken)
    {
        var file = options.Value.Directory.SampleGroupsFile;
        var path = Path.Combine(environment.ContentRootPath, file ?? "");
        if (string.IsNullOrWhiteSpace(file) || !File.Exists(path))
        {
            return [];
        }

        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<List<SampleGroup>>(stream, JsonOptions, cancellationToken) ?? [];
    }
}

/// <summary>
/// Skupine iz Entra ID prek Microsoft Graph. Potrebuje aplikacijski pravici <c>Group.Read.All</c> in <c>GroupMember.Read.All</c>
/// (z admin consentom), poleg <c>User.Read.All</c>.
/// </summary>
public sealed class GraphGroupSource(GraphClientProvider graph) : IGroupSource
{
    public async Task<IReadOnlyList<DirectoryGroup>> ListGroupsAsync(CancellationToken cancellationToken)
    {
        var client = graph.Client;
        var page = await client.Groups.GetAsync(request =>
        {
            request.QueryParameters.Select = ["id", "displayName"];
            request.QueryParameters.Top = 999;
        }, cancellationToken);

        var result = new List<DirectoryGroup>();
        if (page is null)
        {
            return result;
        }

        var iterator = PageIterator<Group, GroupCollectionResponse>.CreatePageIterator(client, page, group =>
        {
            if (group.Id is not null && !string.IsNullOrWhiteSpace(group.DisplayName))
            {
                result.Add(new DirectoryGroup(group.Id, group.DisplayName));
            }

            return true;
        });
        await iterator.IterateAsync(cancellationToken);
        return [.. result.OrderBy(g => g.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LoadMembershipsAsync(IReadOnlyCollection<string> groupIds, CancellationToken cancellationToken)
    {
        var client = graph.Client;
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var groupId in groupIds)
        {
            var members = new List<string>();
            var page = await client.Groups[groupId].TransitiveMembers.GraphUser.GetAsync(request =>
            {
                request.QueryParameters.Select = ["id"];
                request.QueryParameters.Top = 999;
            }, cancellationToken);

            if (page is not null)
            {
                var iterator = PageIterator<User, UserCollectionResponse>.CreatePageIterator(client, page, user =>
                {
                    if (user.Id is not null)
                    {
                        members.Add(user.Id);
                    }

                    return true;
                });
                await iterator.IterateAsync(cancellationToken);
            }

            result[groupId] = members;
        }

        return result;
    }
}
