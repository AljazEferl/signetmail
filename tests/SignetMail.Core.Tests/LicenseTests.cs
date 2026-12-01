using SignetMail.Core.Licensing;

namespace SignetMail.Core.Tests;

public class LicenseTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-10-03T12:00:00Z");

    private static (string Key, string Public, LicenseClaims Claims) Issue(LicenseClaims claims)
    {
        using var key = LicenseCodec.GenerateKey();
        return (LicenseCodec.Sign(claims, key), LicenseCodec.ExportPublicKey(key), claims);
    }

    [Fact]
    public void Signed_license_verifies_and_roundtrips_its_claims()
    {
        var (key, pub, _) = Issue(new LicenseClaims { Customer = "Acme", Kind = LicenseKind.Paid, MaxUsers = 100, ExpiresUtc = Now.AddDays(10) });

        Assert.True(LicenseCodec.TryVerify(key, pub, out var claims));
        Assert.Equal("Acme", claims.Customer);
        Assert.Equal(LicenseKind.Paid, claims.Kind);
        Assert.Equal(100, claims.MaxUsers);
        Assert.Equal(Now.AddDays(10), claims.ExpiresUtc);
    }

    [Fact]
    public void Tampered_payload_is_rejected()
    {
        var (key, pub, _) = Issue(new LicenseClaims { Customer = "Acme", MaxUsers = 10 });
        var parts = key.Split('.');
        // Zamenjamo vsebino z drugo veljavno JSON vsebino (več uporabnikov), podpis ostane star.
        var forged = Convert.ToBase64String("""{"customer":"Acme","kind":"Paid","maxUsers":99999}"""u8.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        Assert.False(LicenseCodec.TryVerify($"{parts[0]}.{forged}.{parts[2]}", pub, out _));
    }

    [Fact]
    public void License_signed_by_another_key_is_rejected()
    {
        var (key, _, _) = Issue(new LicenseClaims { Customer = "Acme" });
        using var other = LicenseCodec.GenerateKey();

        Assert.False(LicenseCodec.TryVerify(key, LicenseCodec.ExportPublicKey(other), out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("SM1.a.b")]
    [InlineData("XX1.e30.AAAA")]
    public void Garbage_is_rejected_without_throwing(string? text)
    {
        using var key = LicenseCodec.GenerateKey();

        Assert.False(LicenseCodec.TryVerify(text, LicenseCodec.ExportPublicKey(key), out _));
    }

    [Fact]
    public void Missing_or_invalid_public_key_rejects_everything()
    {
        var (key, _, _) = Issue(new LicenseClaims());

        Assert.False(LicenseCodec.TryVerify(key, null, out _));
        Assert.False(LicenseCodec.TryVerify(key, "not-a-key", out _));
    }

    [Fact]
    public void Private_key_survives_export_and_import()
    {
        using var key = LicenseCodec.GenerateKey();
        using var again = LicenseCodec.ImportPrivateKey(LicenseCodec.ExportPrivateKey(key));
        var license = LicenseCodec.Sign(new LicenseClaims { Customer = "X" }, again);

        Assert.True(LicenseCodec.TryVerify(license, LicenseCodec.ExportPublicKey(key), out _));
    }

    [Fact]
    public void Community_plan_is_free_without_a_user_limit_or_expiry()
    {
        var status = LicenseEvaluator.Evaluate(null, Now.AddDays(-400), Now, 10, keyConfigured: true, community: true);

        Assert.Equal(LicenseKind.Community, status.Kind);
        Assert.Equal(LicenseState.Active, status.State);
        Assert.Null(status.ExpiresUtc);
        Assert.Null(status.DaysLeft);
        Assert.Equal(0, status.MaxUsers);
        Assert.False(status.OverLimit);
        Assert.True(status.WritesAllowed);
        Assert.True(status.ProFeatures);
    }

    [Fact]
    public void Community_plan_never_limits_or_locks_however_many_users()
    {
        // Odprta koda: pri lastni namestitvi ni ne meje ne zaklepa, tudi pri velikem podjetju.
        var status = LicenseEvaluator.Evaluate(null, Now.AddDays(-400), Now, 5000, true, community: true);

        Assert.False(status.OverLimit);
        Assert.True(status.WritesAllowed);
        Assert.Equal(LicenseState.Active, status.State);
        Assert.True(status.ProFeatures);
    }

    [Fact]
    public void An_issued_key_overrides_the_community_plan()
    {
        var claims = new LicenseClaims { Kind = LicenseKind.Paid, MaxUsers = 200, ExpiresUtc = Now.AddDays(30) };

        var status = LicenseEvaluator.Evaluate(claims, Now.AddDays(-400), Now, 120, true, community: true);

        Assert.Equal(LicenseKind.Paid, status.Kind);
        Assert.Equal(200, status.MaxUsers);
    }

    [Fact]
    public void Built_in_trial_runs_30_days_with_50_users()
    {
        var status = LicenseEvaluator.Evaluate(null, Now.AddDays(-5), Now, 10, keyConfigured: true);

        Assert.True(status.IsBuiltInTrial);
        Assert.Equal(LicenseState.Active, status.State);
        Assert.Equal(LicenseKind.Trial, status.Kind);
        Assert.Equal(25, status.DaysLeft);
        Assert.Equal(50, status.MaxUsers);
        Assert.True(status.WritesAllowed);
    }

    [Fact]
    public void Built_in_trial_locks_changes_right_after_it_ends_but_has_no_grace()
    {
        var status = LicenseEvaluator.Evaluate(null, Now.AddDays(-31), Now, 10, true);

        Assert.Equal(LicenseState.Expired, status.State);
        Assert.False(status.WritesAllowed);
    }

    [Fact]
    public void Trial_over_the_user_limit_locks_changes()
    {
        var status = LicenseEvaluator.Evaluate(null, Now.AddDays(-5), Now, 51, true);

        Assert.True(status.OverLimit);
        Assert.False(status.WritesAllowed);
    }

    [Theory]
    [InlineData(90, false, true)]
    [InlineData(100, false, true)]
    [InlineData(115, true, true)]   // do 20 % prekoračitve samo opozorilo
    [InlineData(120, true, true)]
    [InlineData(125, true, false)]  // močna prekoračitev zaklene spremembe
    public void Paid_license_tolerates_moderate_overage(int active, bool over, bool writes)
    {
        var claims = new LicenseClaims { Kind = LicenseKind.Paid, MaxUsers = 100, ExpiresUtc = Now.AddDays(10) };

        var status = LicenseEvaluator.Evaluate(claims, Now.AddDays(-5), Now, active, true);

        Assert.Equal(over, status.OverLimit);
        Assert.Equal(writes, status.WritesAllowed);
    }

    [Fact]
    public void Paid_license_has_a_14_day_grace_period_then_locks_changes()
    {
        var claims = new LicenseClaims { Kind = LicenseKind.Paid, MaxUsers = 100, ExpiresUtc = Now };

        var grace = LicenseEvaluator.Evaluate(claims, Now.AddDays(-400), Now.AddDays(13), 10, true);
        var expired = LicenseEvaluator.Evaluate(claims, Now.AddDays(-400), Now.AddDays(15), 10, true);

        Assert.Equal(LicenseState.Grace, grace.State);
        Assert.True(grace.WritesAllowed);
        Assert.Equal(LicenseState.Expired, expired.State);
        Assert.False(expired.WritesAllowed);
    }

    [Fact]
    public void Internal_license_never_expires_and_has_no_user_limit()
    {
        var claims = new LicenseClaims { Kind = LicenseKind.Internal, ExpiresUtc = Now.AddDays(-999), MaxUsers = 1 };

        var status = LicenseEvaluator.Evaluate(claims, Now.AddDays(-2000), Now, 5000, true);

        Assert.Equal(LicenseState.Active, status.State);
        Assert.Null(status.ExpiresUtc);
        Assert.Equal(0, status.MaxUsers);
        Assert.False(status.OverLimit);
        Assert.True(status.WritesAllowed);
    }

    [Fact]
    public void License_without_expiry_or_user_limit_is_unrestricted()
    {
        var status = LicenseEvaluator.Evaluate(new LicenseClaims { Kind = LicenseKind.Paid }, Now.AddDays(-2000), Now, 100000, true);

        Assert.Equal(LicenseState.Active, status.State);
        Assert.True(status.WritesAllowed);
        Assert.Null(status.DaysLeft);
    }
}
