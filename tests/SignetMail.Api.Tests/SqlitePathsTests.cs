using SignetMail.Api.Data;

namespace SignetMail.Api.Tests;

public sealed class SqlitePathsTests
{
    [Fact]
    public void Key_ring_sits_next_to_an_absolute_database()
    {
        var root = Path.Combine(Path.GetTempPath(), $"signetmail-{Guid.NewGuid():N}");
        var database = Path.Combine(root, "data", "signetmail.db");
        try
        {
            var keys = SqlitePaths.KeyRingDirectory($"Data Source={database}", contentRoot: "/elsewhere");

            Assert.Equal(Path.Combine(root, "data", "keys"), keys);
            Assert.True(Directory.Exists(keys));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Key_ring_of_a_relative_database_resolves_against_the_content_root()
    {
        var root = Path.Combine(Path.GetTempPath(), $"signetmail-{Guid.NewGuid():N}");
        try
        {
            var keys = SqlitePaths.KeyRingDirectory("Data Source=data/signetmail.db", root);

            Assert.Equal(Path.Combine(root, "data", "keys"), keys);
            Assert.True(Directory.Exists(keys));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("Data Source=:memory:")]
    [InlineData("Data Source=file:test?mode=memory")]
    public void Databases_without_a_file_have_no_key_ring(string connectionString)
    {
        Assert.Null(SqlitePaths.KeyRingDirectory(connectionString, Path.GetTempPath()));
    }
}
