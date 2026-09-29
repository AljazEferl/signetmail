using Microsoft.Data.Sqlite;

namespace SignetMail.Api.Data;

public static class SqlitePaths
{
    /// <summary>
    /// Relativno pot SQLite datoteke razreši glede na content root in ustvari mapo,
    /// da je lokacija baze enaka ne glede na to, iz katere mape se API zažene.
    /// </summary>
    public static string Resolve(string connectionString, string contentRoot)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString);
        if (!string.IsNullOrWhiteSpace(builder.DataSource)
            && builder.DataSource != ":memory:"
            && !builder.DataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            var path = Path.IsPathRooted(builder.DataSource) ? builder.DataSource : Path.Combine(contentRoot, builder.DataSource);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            builder.DataSource = path;
        }

        return builder.ToString();
    }
}
