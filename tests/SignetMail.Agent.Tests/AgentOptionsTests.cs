namespace SignetMail.Agent.Tests;

public sealed class AgentOptionsTests : IDisposable
{
    private readonly string _config = Path.Combine(Path.GetTempPath(), $"signetmail-agent-{Guid.NewGuid():N}.json");

    [Fact]
    public void Loads_config_file_and_args_override_it()
    {
        File.WriteAllText(_config, """
            {
              // komentarji so dovoljeni
              "apiBaseUrl": "https://iz-datoteke/",
              "signatureName": "Moj podpis",
            }
            """);

        var options = AgentOptions.FromArgs(["--api-url", "https://iz-argumenta", "--force"], _config);

        Assert.Equal("https://iz-argumenta", options.ApiBaseUrl);
        Assert.Equal("Moj podpis", options.SignatureName);
        Assert.True(options.Force);
        Assert.False(options.DryRun);
    }

    [Fact]
    public void Auth_mode_comes_from_config_and_args_override_it()
    {
        File.WriteAllText(_config, """{ "apiBaseUrl": "https://x/", "auth": "entra" }""");

        Assert.Equal(AgentAuthMode.Entra, AgentOptions.FromArgs([], _config).Auth);
        var overridden = AgentOptions.FromArgs(["--auth", "kerberos", "--sign-in"], _config);
        Assert.Equal(AgentAuthMode.Kerberos, overridden.Auth);
        Assert.True(overridden.SignIn);
        Assert.Throws<AgentException>(() => AgentOptions.FromArgs(["--auth", "nekaj"], _config));
    }

    [Fact]
    public void Missing_config_file_gives_defaults()
    {
        var options = AgentOptions.FromArgs([], _config);

        Assert.Equal("SignetMail", options.SignatureName);
        Assert.True(options.SetAsDefault);
        Assert.True(options.DisableRoamingSignatures);
        Assert.Equal(AgentAuthMode.Auto, options.Auth);
    }

    [Theory]
    [InlineData("https://signetmail.example.local", "https://signetmail.example.local/")]
    [InlineData("https://signetmail.example.local/api-root", "https://signetmail.example.local/api-root/")]
    public void Base_uri_always_ends_with_slash(string input, string expected)
    {
        Assert.Equal(expected, new AgentOptions { ApiBaseUrl = input }.GetApiBaseUri().ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("ni-url")]
    [InlineData("ftp://strežnik/")]
    public void Invalid_base_uri_throws_agent_exception(string input)
    {
        Assert.Throws<AgentException>(() => new AgentOptions { ApiBaseUrl = input }.GetApiBaseUri());
    }

    public void Dispose()
    {
        if (File.Exists(_config))
        {
            File.Delete(_config);
        }
    }
}
