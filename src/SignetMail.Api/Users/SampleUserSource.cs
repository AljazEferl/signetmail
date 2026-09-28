using System.Text.Json;
using Microsoft.Extensions.Options;
using SignetMail.Core.Models;

namespace SignetMail.Api.Users;

public interface IUserSource
{
    Task<IReadOnlyList<UserProfile>> LoadAllAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Bere testne uporabnike iz JSON datoteke — za lokalni razvoj brez tenanta.
/// Če obstaja še <c>LocalSampleFile</c> (privzeto sample-users.local.json, v .gitignore),
/// se njeni uporabniki dodajo; z istim <c>id</c> povozijo tiste iz skupne datoteke.
/// </summary>
public sealed class SampleUserSource(IOptions<SignetMailOptions> options, IHostEnvironment environment) : IUserSource
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<UserProfile>> LoadAllAsync(CancellationToken cancellationToken)
    {
        var directory = options.Value.Directory;
        var users = await ReadAsync(Path.Combine(environment.ContentRootPath, directory.SampleFile), cancellationToken);

        if (!string.IsNullOrWhiteSpace(directory.LocalSampleFile))
        {
            var localPath = Path.Combine(environment.ContentRootPath, directory.LocalSampleFile);
            if (File.Exists(localPath))
            {
                var local = await ReadAsync(localPath, cancellationToken);
                var localIds = local.Select(u => u.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
                users = [.. users.Where(u => !localIds.Contains(u.Id)), .. local];
            }
        }

        return users;
    }

    private static async Task<List<UserProfile>> ReadAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<List<UserProfile>>(stream, JsonOptions, cancellationToken) ?? [];
    }
}
