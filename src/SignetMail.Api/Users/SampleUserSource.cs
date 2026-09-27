using System.Text.Json;
using Microsoft.Extensions.Options;
using SignetMail.Core.Models;

namespace SignetMail.Api.Users;

public interface IUserSource
{
    Task<IReadOnlyList<UserProfile>> LoadAllAsync(CancellationToken cancellationToken);
}

/// <summary>Bere testne uporabnike iz JSON datoteke — za lokalni razvoj brez tenanta.</summary>
public sealed class SampleUserSource(IOptions<SignetMailOptions> options, IHostEnvironment environment) : IUserSource
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<UserProfile>> LoadAllAsync(CancellationToken cancellationToken)
    {
        var path = Path.Combine(environment.ContentRootPath, options.Value.Directory.SampleFile);
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<List<UserProfile>>(stream, JsonOptions, cancellationToken) ?? [];
    }
}
