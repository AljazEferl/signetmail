namespace SignetMail.Core.Licensing;

public enum LicenseState
{
    /// <summary>Veljavna licenca ali preizkusno obdobje v teku.</summary>
    Active,

    /// <summary>Licenca je potekla, a je še odlog (14 dni): vse deluje, portal opozarja.</summary>
    Grace,

    /// <summary>Licenca/preizkus je potekel: izdani podpisi delujejo naprej, spremembe so zaklenjene.</summary>
    Expired,
}

/// <summary>Rezultat ocene licence ob določenem času.</summary>
public sealed record LicenseStatus(
    LicenseState State,
    LicenseKind Kind,
    bool IsBuiltInTrial,
    string Customer,
    DateTimeOffset? ExpiresUtc,
    int? DaysLeft,
    int MaxUsers,
    int ActiveUsers,
    bool OverLimit,
    bool WritesAllowed,
    bool KeyConfigured,
    string? LicenseId,
    bool ProFeatures = true);

/// <summary>
/// Pravila licenciranja. Načelo: strežnik je v poti vsakega maila, zato se nikoli ne zlomi —
/// podpisi, ki so že objavljeni, delujejo ne glede na licenco; zaklenejo se samo spremembe v portalu.
/// </summary>
public static class LicenseEvaluator
{
    public const int TrialDays = 30;
    public const int TrialMaxUsers = 50;
    public const int GraceDays = 14;

    /// <summary>
    /// Brezplačna meja aktivnih uporabnikov v načrtu Community. 0 = brez omejitve: SignetMail je odprta koda
    /// pod AGPL-3.0, zato lastna namestitev nima ne meje ne zaklepa. Ključi so samo za komercialne stranke in preizkuse.
    /// </summary>
    public const int FreeUsers = 0;

    /// <summary>
    /// Imena funkcij, ki jih je mogoče vezati na licenco. V načrtu Community so vse na voljo brez omejitve;
    /// polje ostaja za izdane licence, ki bi obseg omejile po dogovoru.
    /// </summary>
    public static readonly string[] ProFeatureNames = ["campaigns", "connections", "overview"];

    /// <summary>Plačana licenca sme prekoračiti število uporabnikov za ta delež, preden se spremembe zaklenejo.</summary>
    public const double PaidOverageTolerance = 0.20;

    /// <param name="claims">Veljavna licenca ali null (ni ključa / ključ ni veljaven → vgrajeni trial).</param>
    /// <param name="trialStartedUtc">Prvi zagon sistema (začetek vgrajenega trial obdobja).</param>
    /// <param name="activeUsers">Različni uporabniki, ki so prejeli podpis v zadnjih 30 dneh.</param>
    public static LicenseStatus Evaluate(LicenseClaims? claims, DateTimeOffset trialStartedUtc, DateTimeOffset now, int activeUsers, bool keyConfigured, bool community = false)
    {
        var builtIn = claims is null;
        var kind = claims?.Kind ?? (community ? LicenseKind.Community : LicenseKind.Trial);
        var expires = claims is null ? (community ? null : trialStartedUtc.AddDays(TrialDays)) : claims.ExpiresUtc;
        var maxUsers = claims is null ? (community ? 0 : TrialMaxUsers) : claims.MaxUsers;
        if (kind == LicenseKind.Internal)
        {
            maxUsers = 0;
        }

        // Odlog velja za izdane licence; vgrajeni preizkus se po izteku takoj zaklene (nobenih podpisov ne ustavi).
        var grace = builtIn ? 0 : GraceDays;
        var state = expires is null || now < expires ? LicenseState.Active
            : now < expires.Value.AddDays(grace) ? LicenseState.Grace
            : LicenseState.Expired;
        if (kind == LicenseKind.Internal)
        {
            state = LicenseState.Active;
            expires = null;
        }

        var over = maxUsers > 0 && activeUsers > maxUsers;
        var hardCap = maxUsers <= 0 ? int.MaxValue
            : kind == LicenseKind.Paid ? (int)Math.Ceiling(maxUsers * (1 + PaidOverageTolerance))
            : maxUsers;
        // Community: nikoli zaklep in nobene meje — koda je odprta, omejevati bi bilo le navidezno.
        var writesAllowed = kind == LicenseKind.Community || (state != LicenseState.Expired && activeUsers <= hardCap);
        int? daysLeft = expires is null ? null : (int)Math.Ceiling((expires.Value - now).TotalDays);

        return new LicenseStatus(
            state, kind, builtIn, claims?.Customer ?? "", expires, daysLeft, maxUsers, activeUsers, over, writesAllowed, keyConfigured, claims?.Id,
            ProFeatures: kind != LicenseKind.Community || FreeUsers <= 0 || activeUsers <= FreeUsers);
    }
}
