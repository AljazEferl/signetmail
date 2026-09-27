using SignetMail.Agent.Outlook;
using SignetMail.Core.Models;

namespace SignetMail.Agent.Tests;

public sealed class SyncRunnerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "signetmail-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeSource _source = new();
    private readonly FakeOutlook _outlook;
    private readonly AgentStateStore _state;
    private readonly AgentOptions _options = new() { ApiBaseUrl = "https://x/" };

    public SyncRunnerTests()
    {
        _outlook = new FakeOutlook(Path.Combine(_root, "Signatures"));
        _state = new AgentStateStore(Path.Combine(_root, "state.json"));
    }

    private SyncRunner Runner() =>
        new(_source, _outlook, dir => new SignatureFileWriter(dir), _state, new NullLog(), TimeProvider.System);

    [Fact]
    public async Task First_run_writes_both_signatures_and_applies_settings()
    {
        var result = await Runner().RunAsync(_options, CancellationToken.None);

        Assert.True(result.FilesWritten);
        Assert.True(File.Exists(Path.Combine(_outlook.Directory, "SignetMail.htm")));
        Assert.True(File.Exists(Path.Combine(_outlook.Directory, "SignetMail Reply.htm")));
        Assert.NotNull(_outlook.Defaults);
        Assert.Equal("SignetMail", _outlook.Defaults.Value.New);
        Assert.Equal("SignetMail Reply", _outlook.Defaults.Value.Reply);
        Assert.True(_outlook.RoamingDisabled);
        Assert.Equal("n1", _state.Load().NewHash);
    }

    [Fact]
    public async Task Second_run_with_same_hash_does_not_rewrite()
    {
        await Runner().RunAsync(_options, CancellationToken.None);
        var second = await Runner().RunAsync(_options, CancellationToken.None);

        Assert.False(second.FilesWritten);
    }

    [Fact]
    public async Task Changed_hash_rewrites_files()
    {
        await Runner().RunAsync(_options, CancellationToken.None);
        _source.NewHash = "n2";

        var result = await Runner().RunAsync(_options, CancellationToken.None);

        Assert.True(result.FilesWritten);
        Assert.Equal("n2", _state.Load().NewHash);
    }

    [Fact]
    public async Task Deleted_file_is_restored_even_with_same_hash()
    {
        await Runner().RunAsync(_options, CancellationToken.None);
        File.Delete(Path.Combine(_outlook.Directory, "SignetMail.txt"));

        var result = await Runner().RunAsync(_options, CancellationToken.None);

        Assert.True(result.FilesWritten);
    }

    [Fact]
    public async Task Force_always_rewrites()
    {
        await Runner().RunAsync(_options, CancellationToken.None);

        var result = await Runner().RunAsync(_options with { Force = true }, CancellationToken.None);

        Assert.True(result.FilesWritten);
    }

    [Fact]
    public async Task Dry_run_changes_nothing()
    {
        var result = await Runner().RunAsync(_options with { DryRun = true }, CancellationToken.None);

        Assert.False(result.FilesWritten);
        Assert.False(Directory.Exists(_outlook.Directory));
        Assert.Null(_outlook.Defaults);
        Assert.False(_outlook.RoamingDisabled);
        Assert.Null(_state.Load().NewHash);
    }

    [Fact]
    public async Task Settings_can_be_turned_off()
    {
        await Runner().RunAsync(_options with { SetAsDefault = false, DisableRoamingSignatures = false }, CancellationToken.None);

        Assert.Null(_outlook.Defaults);
        Assert.False(_outlook.RoamingDisabled);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private sealed class FakeSource : ISignatureSource
    {
        public string NewHash { get; set; } = "n1";

        public Task<RenderedSignature> GetAsync(SignatureKind kind, CancellationToken cancellationToken) =>
            Task.FromResult(kind == SignatureKind.Reply
                ? new RenderedSignature("default", kind, "<i>kratek</i>", "kratek", "r1")
                : new RenderedSignature("default", kind, "<b>polni</b>", "polni", NewHash));
    }

    private sealed class FakeOutlook(string directory) : IOutlookSettings
    {
        public string Directory { get; } = directory;
        public (string New, string Reply)? Defaults { get; private set; }
        public bool RoamingDisabled { get; private set; }

        public string GetSignaturesDirectory() => Directory;
        public void SetDefaultSignatures(string newSignatureName, string replySignatureName) => Defaults = (newSignatureName, replySignatureName);
        public void DisableRoamingSignatures() => RoamingDisabled = true;
    }

    private sealed class NullLog : IAgentLog
    {
        public void Info(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }
}
