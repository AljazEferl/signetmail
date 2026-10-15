using SignetMail.Agent;
using SignetMail.Agent.Outlook;

// Izhodne kode (vidne v Task Schedulerju kot "Last Run Result"):
//   0 = uspeh ali agent že teče, 1 = napaka, 2 = ni Windows
const int Success = 0;
const int Failure = 1;
const int NotWindows = 2;

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("SignetMail.Agent teče samo na Windows.");
    return NotWindows;
}

// Hkrati sme teči samo en agent na uporabnika (npr. prijava + periodični zagon).
using var mutex = new Mutex(initiallyOwned: true, @"Local\SignetMail.Agent", out var isOnlyInstance);
if (!isOnlyInstance)
{
    return Success;
}

var dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SignetMail");
var log = new FileAgentLog(Path.Combine(dataDirectory, "agent.log"));

try
{
    var options = AgentOptions.FromArgs(args, Path.Combine(AppContext.BaseDirectory, AgentOptions.DefaultConfigFileName));
    log.Info($"Zagon agenta, API {options.ApiBaseUrl}, prijava {options.Auth}{(options.Force ? " --force" : "")}{(options.DryRun ? " --dry-run" : "")}");

    var apiBase = options.GetApiBaseUri();
    using var api = new SignatureApiClient(apiBase, TimeSpan.FromSeconds(Math.Max(5, options.TimeoutSeconds)), options.Auth,
        new EntraTokenProvider(apiBase, options.SignIn, log));
    var runner = new SyncRunner(
        api,
        new WindowsOutlookSettings(options.OfficeVersion),
        directory => new SignatureFileWriter(directory),
        new AgentStateStore(Path.Combine(dataDirectory, "state.json")),
        log,
        TimeProvider.System);

    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
    await runner.RunAsync(options, timeout.Token);
    log.Info("Končano.");
    return Success;
}
catch (AgentException ex)
{
    log.Error(ex.Message);
    return Failure;
}
catch (Exception ex)
{
    log.Error("Nepričakovana napaka", ex);
    return Failure;
}
