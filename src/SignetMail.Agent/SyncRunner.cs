using SignetMail.Agent.Outlook;
using SignetMail.Core.Models;

namespace SignetMail.Agent;

internal sealed record SyncResult(bool FilesWritten, string NewHash, string ReplyHash);

/// <summary>
/// En cikel agenta: pridobi oba podpisa, zapiše datoteke, če so se spremenile,
/// in uveljavi nastavitve Outlooka. Brez odvisnosti od Windows, zato je v celoti testabilen.
/// </summary>
internal sealed class SyncRunner(
    ISignatureSource source,
    IOutlookSettings outlook,
    Func<string, SignatureFileWriter> writerFactory,
    AgentStateStore stateStore,
    IAgentLog log,
    TimeProvider time)
{
    public async Task<SyncResult> RunAsync(AgentOptions options, CancellationToken cancellationToken)
    {
        var newSignature = await source.GetAsync(SignatureKind.New, cancellationToken);
        var replySignature = await source.GetAsync(SignatureKind.Reply, cancellationToken);
        log.Info($"Prejeto: predloga '{newSignature.TemplateId}', hash nov={newSignature.Hash} odgovor={replySignature.Hash}");

        var writer = writerFactory(outlook.GetSignaturesDirectory());
        var state = stateStore.Load();

        var needsWrite = options.Force
                         || state.NewHash != newSignature.Hash
                         || state.ReplyHash != replySignature.Hash
                         || !writer.Exists(options.SignatureName)
                         || !writer.Exists(options.ReplySignatureName);

        if (options.DryRun)
        {
            log.Info($"Dry run: {(needsWrite ? "datoteke bi bile zapisane" : "brez sprememb")} v {writer.SignaturesDirectory}");
            return new SyncResult(false, newSignature.Hash, replySignature.Hash);
        }

        if (needsWrite)
        {
            writer.Write(options.SignatureName, newSignature);
            writer.Write(options.ReplySignatureName, replySignature);
            log.Info($"Podpisa zapisana v {writer.SignaturesDirectory}");
        }
        else
        {
            log.Info("Podpisa nespremenjena, datotek ne prepisujem.");
        }

        // Nastavitve uveljavimo ob vsakem zagonu (poceni), da ostanejo, tudi če jih kdo ročno spremeni.
        if (options.DisableRoamingSignatures)
        {
            outlook.DisableRoamingSignatures();
        }

        if (options.SetAsDefault)
        {
            outlook.SetDefaultSignatures(options.SignatureName, options.ReplySignatureName);
        }

        stateStore.Save(new AgentState
        {
            NewHash = newSignature.Hash,
            ReplyHash = replySignature.Hash,
            LastSuccessUtc = time.GetUtcNow(),
        });

        return new SyncResult(needsWrite, newSignature.Hash, replySignature.Hash);
    }
}
