using System.Text.Json;

namespace SignetMail.Agent;

/// <summary>Kaj je agent nazadnje zapisal — da ne prepisuje datotek brez potrebe.</summary>
internal sealed record AgentState
{
    public string? NewHash { get; init; }
    public string? ReplyHash { get; init; }
    public DateTimeOffset? LastSuccessUtc { get; init; }
}

internal sealed class AgentStateStore(string path)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public AgentState Load()
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<AgentState>(File.ReadAllText(path), JsonOptions) ?? new AgentState()
                : new AgentState();
        }
        catch (JsonException)
        {
            // Pokvarjeno stanje ni razlog za napako — naslednji zagon pač vse zapiše na novo.
            return new AgentState();
        }
    }

    public void Save(AgentState state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(state, JsonOptions));
    }
}
