using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api.Data;
using SignetMail.Api.Signatures;
using SignetMail.Api.Users;
using SignetMail.Core.Campaigns;
using SignetMail.Core.Html;
using SignetMail.Core.Import;
using SignetMail.Core.Models;
using SignetMail.Core.Rendering;

namespace SignetMail.Api.Portal;

/// <summary>
/// API za upravljavski portal: /api/portal/*. Vsak endpoint najprej preveri pravice prijavljene osebe
/// (<see cref="AccessContext"/>); vse spremembe se zapišejo v revizijsko sled.
/// </summary>
public static partial class PortalEndpoints
{
    public static void MapPortalApi(this IEndpointRouteBuilder app)
    {
        var portal = app.MapGroup("/api/portal")
            .RequireAuthorization()
            .AddEndpointFilter(async (context, next) =>
            {
                var user = PortalUser.From(context.HttpContext.User);
                if (user is null)
                {
                    return Problem(StatusCodes.Status403Forbidden, "Prijava ne vsebuje UPN; portal zahteva prijavo z Entra ID.");
                }

                var db = context.HttpContext.RequestServices.GetRequiredService<SignetMailDbContext>();
                context.HttpContext.Items[typeof(AccessContext)] =
                    await AccessContext.LoadAsync(db, user, context.HttpContext.RequestAborted);
                return await next(context);
            })
            .AddEndpointFilter(async (context, next) =>
            {
                // Licenca: izdani podpisi delujejo vedno; ob izteku (ali močni prekoračitvi) se zaklenejo samo spremembe.
                var request = context.HttpContext.Request;
                if (IsProFeature(request))
                {
                    var pro = await context.HttpContext.RequestServices.GetRequiredService<Licensing.LicenseService>().GetStatusAsync(context.HttpContext.RequestAborted);
                    if (!pro.ProFeatures)
                    {
                        return Problem(402, $"This is a Pro feature (campaigns, AI connections, overview and users). Above {SignetMail.Core.Licensing.LicenseEvaluator.FreeUsers} active users it needs a license (info@signetmail.si). Published signatures and existing campaigns keep working.");
                    }
                }

                if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method) && !IsAllowedWithoutLicense(request.Path))
                {
                    var services = context.HttpContext.RequestServices;
                    if (!request.Path.StartsWithSegments("/api/portal/telemetry")
                        && await Telemetry.TelemetryStore.AcceptanceMissingAsync(services.GetRequiredService<SignetMailDbContext>(),
                            services.GetRequiredService<IOptions<SignetMailOptions>>().Value.Telemetry, context.HttpContext.RequestAborted))
                    {
                        return Problem(403, "Licence terms not accepted. An Owner must accept the terms (shown at sign-in) before changes can be made. Published signatures keep working.");
                    }

                    var license = services.GetRequiredService<Licensing.LicenseService>();
                    var status = await license.GetStatusAsync(context.HttpContext.RequestAborted);
                    if (!status.WritesAllowed)
                    {
                        return Problem(402, status.State == SignetMail.Core.Licensing.LicenseState.Expired
                            ? "The license has expired. Published signatures keep working, but changes are locked until a new license key is applied (License page)."
                            : "The number of active users is far above the license limit. Published signatures keep working, but changes are locked until the license is extended (License page).");
                    }
                }

                return await next(context);
            });

        portal.MapGet("/me", GetMe);
        portal.MapGet("/export", ExportData);

        portal.MapGet("/organizations", ListOrganizations);
        portal.MapPost("/organizations", CreateOrganization);
        portal.MapPut("/organizations/{id:guid}", UpdateOrganization);
        portal.MapDelete("/organizations/{id:guid}", DeleteOrganization);
        portal.MapPost("/organizations/{id:guid}/logo", UploadLogo);

        portal.MapGet("/organizations/{id:guid}/templates", ListTemplates);
        portal.MapPost("/organizations/{id:guid}/templates", CreateTemplate);
        portal.MapGet("/templates/{id:guid}", GetTemplate);
        portal.MapPut("/templates/{id:guid}", UpdateTemplate);
        portal.MapDelete("/templates/{id:guid}", DeleteTemplate);
        portal.MapPost("/templates/{id:guid}/submit", SubmitTemplate);
        portal.MapPost("/templates/{id:guid}/publish", PublishTemplate);
        portal.MapPost("/templates/{id:guid}/disable", DisableTemplate);
        portal.MapPost("/templates/{id:guid}/enable", EnableTemplate);
        portal.MapGet("/templates/{id:guid}/versions", ListVersions);
        portal.MapPost("/templates/{id:guid}/versions/{version:int}/restore", RestoreVersion);
        portal.MapPost("/templates/{id:guid}/preview", PreviewTemplate);
        portal.MapPost("/import", ImportSignature);

        portal.MapGet("/rules", ListRules);
        portal.MapPost("/organizations/{id:guid}/rules", CreateRule);
        portal.MapPut("/rules/{id:guid}", UpdateRule);
        portal.MapDelete("/rules/{id:guid}", DeleteRule);

        portal.MapGet("/access", ListAccess);
        portal.MapPost("/access", GrantAccess);
        portal.MapDelete("/access/{id:guid}", RevokeAccess);

        portal.MapGet("/directory/users", SearchDirectory);
        portal.MapGet("/directory/groups", SearchGroups);
        portal.MapGet("/resolve", Resolve);
        portal.MapGet("/audit", ListAudit);
        MapCampaigns(portal);
        MapLicense(portal);
        MapTelemetry(portal);
        MapGoogle(portal);
        MapConnections(portal);
        MapOverview(portal);
        MapImages(portal);
        MapNotifications(portal);
        MapPersonalFields(portal);
    }

    // ---------------------------------------------------------------- pomožno

    private static AccessContext Access(HttpContext http) => (AccessContext)http.Items[typeof(AccessContext)]!;

    private static IResult Problem(int status, string detail) => Results.Problem(detail: detail, statusCode: status, title: status switch
    {
        400 => "Neveljavna zahteva",
        403 => "Ni dovoljenja",
        404 => "Ni najdeno",
        402 => "License",
        409 => "Spor",
        _ => null,
    });

    private static IResult Forbidden(string detail = "Za to dejanje nimate dovoljenja.") => Problem(403, detail);

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,62}$")]
    private static partial Regex SlugPattern();

    private static bool IsValidSlug(string? slug) => slug is not null && SlugPattern().IsMatch(slug);

    private static string Actor(AccessContext access) => access.User.Upn;

    private static TemplateSummaryDto ToSummary(SignatureTemplate t, AccessContext access) => new(
        t.Id, t.OrganizationId, t.Slug, t.Name, t.Description, t.Status, t.PublishedVersion,
        t.HasUnpublishedChanges, t.ReviewRequested, t.ReviewRequestedBy, t.UpdatedUtc, t.UpdatedBy,
        access.RoleForTemplate(t.Id));

    private static IResult? ValidateTemplate(LiquidSignatureRenderer renderer, string slug, string newHtml, string newText, string? replyHtml, string? replyText)
    {
        if (string.IsNullOrWhiteSpace(newHtml) || string.IsNullOrWhiteSpace(newText))
        {
            return Problem(400, "HTML in tekstovna verzija podpisa za nov mail sta obvezni.");
        }

        try
        {
            renderer.Compile(new SignatureTemplateSource
            {
                Id = slug,
                NewHtml = newHtml,
                NewText = newText,
                ReplyHtml = string.IsNullOrWhiteSpace(replyHtml) ? null : replyHtml,
                ReplyText = string.IsNullOrWhiteSpace(replyText) ? null : replyText,
            });
            return null;
        }
        catch (TemplateCompilationException ex)
        {
            return Problem(400, ex.Message);
        }
    }

    /// <summary>Podpis ne sme vsebovati skript, obdelovalcev dogodkov, javascript: povezav ipd. (velja za vse vloge).</summary>
    private static IResult? CheckHtmlSafe(params string?[] htmlParts)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var html in htmlParts)
        {
            if (string.IsNullOrWhiteSpace(html)) continue;
            if (html.Length > HtmlParser.MaxLength) return Problem(413, $"Signature HTML is too long (max {HtmlParser.MaxLength / 1024} KB).");
            foreach (var item in SignatureHtmlSanitizer.Run(html).Dangerous) found.Add(item);
        }

        return found.Count == 0
            ? null
            : Problem(400, "The signature contains elements that are not allowed in e-mail signatures: " + string.Join(", ", found) + ". Remove them and save again.");
    }

    private const string StarterHtml = """
        {%- assign accent = org.accentColor | default: "#0f766e" -%}
        <table cellpadding="0" cellspacing="0" border="0" role="presentation" style="border-collapse:collapse;font-family:Arial,Helvetica,sans-serif;font-size:13px;line-height:18px;color:#1f2937;">
          <tr>
            <td style="padding:0 0 0 12px;border-left:3px solid {{ accent }};">
              <b style="font-size:15px;color:#111827;">{{ user.displayName }}</b>
              {%- if user.jobTitle %}<br><span style="color:#4b5563;">{{ user.jobTitle }}</span>{% endif %}
              {%- if user.businessPhone %}<br>T {{ user.businessPhone }}{% endif %}
              {%- if user.mail %}<br>E <a href="mailto:{{ user.mail }}" style="color:#1f2937;text-decoration:none;">{{ user.mail }}</a>{% endif %}
              <br><b style="color:{{ accent }};">{{ user.companyName | default: org.name }}</b>
            </td>
          </tr>
        </table>
        """;

    private const string StarterText = """
        {{ user.displayName }}
        {%- if user.jobTitle %}
        {{ user.jobTitle }}
        {%- endif %}
        {{ user.companyName | default: org.name }}
        """;

    // ---------------------------------------------------------------- jaz

    private static IResult GetMe(HttpContext http, SignetMail.Api.Tenancy.TenantContext tenants, SignetMail.Api.Tenancy.TenantStore store, Microsoft.Extensions.Options.IOptions<SignetMailOptions> options)
    {
        var access = Access(http);
        // SaaS: dokler stranka ni dala administratorskega soglasja, imenika ni mogoče brati.
        var consentRequired = tenants.MultiTenant && options.Value.Directory.Source == "Graph"
            && tenants.CurrentId != tenants.DefaultId && store.Get(tenants.CurrentId) is { ConsentedUtc: null };
        return Results.Ok(new MeDto(access.User.Upn, access.User.DisplayName, access.GlobalRole, access.IsOwner, access.HasAnyRole, access.User.GroupsOverage, consentRequired,
            SignetMail.Api.Platform.PlatformEndpoints.IsPlatformAdmin(http, tenants, options.Value)));
    }

    /// <summary>Izvoz vseh podatkov stranke (predloge, pravila, kampanje, dostopi, dnevnik) v JSON. Samo Lastnik; brez žetonov in licenčnih zapisov.</summary>
    private static async Task<IResult> ExportData(HttpContext http, SignetMailDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (!Access(http).IsOwner)
        {
            return Forbidden("Podatke lahko izvozi samo Lastnik.");
        }

        var export = new
        {
            exportedUtc = time.GetUtcNow(),
            organizations = await db.Organizations.AsNoTracking().ToListAsync(ct),
            templates = await db.Templates.AsNoTracking().ToListAsync(ct),
            templateVersions = await db.TemplateVersions.AsNoTracking().ToListAsync(ct),
            rules = await db.Rules.AsNoTracking().ToListAsync(ct),
            campaigns = await db.Campaigns.AsNoTracking().ToListAsync(ct),
            campaignStats = await db.CampaignStats.AsNoTracking().ToListAsync(ct),
            roleAssignments = await db.RoleAssignments.AsNoTracking().ToListAsync(ct),
            audit = await db.Audit.AsNoTracking().OrderBy(a => a.TimestampUtc).ToListAsync(ct),
        };
        http.Response.Headers.ContentDisposition = $"attachment; filename=\"signetmail-export-{time.GetUtcNow():yyyyMMdd}.json\"";
        return Results.Json(export);
    }

    // ---------------------------------------------------------------- organizacije

    private static async Task<IResult> ListOrganizations(HttpContext http, SignetMailDbContext db, CancellationToken ct)
    {
        var access = Access(http);
        var visible = access.VisibleOrganizations();
        var counts = await db.Templates.GroupBy(t => t.OrganizationId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);

        var result = access.Tree.All
            .Where(o => visible.Contains(o.Id))
            .OrderBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(o => new OrganizationDto(
                o.Id, o.Slug, o.Name, o.ParentId, o.GetFields(), access.Tree.EffectiveFields(o.Id),
                access.RoleForOrganization(o.Id), counts.GetValueOrDefault(o.Id), o.UpdatedUtc))
            .ToList();
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateOrganization(OrganizationInput input, HttpContext http, SignetMailDbContext db, SignatureConfigCache cache, CancellationToken ct)
    {
        var access = Access(http);
        var slug = input.Slug?.Trim().ToLowerInvariant();
        if (!IsValidSlug(slug))
        {
            return Problem(400, "Slug: 2–63 znakov, male črke, številke in vezaji (npr. \"primer\").");
        }

        if (string.IsNullOrWhiteSpace(input.Name))
        {
            return Problem(400, "Ime je obvezno.");
        }

        if (input.ParentId is { } parentId)
        {
            if (access.Tree.Find(parentId) is null) return Problem(404, "Nadrejena organizacija ne obstaja.");
            if (access.RoleForOrganization(parentId) < PortalRole.Admin) return Forbidden("Za novo organizacijo potrebujete vlogo Admin na nadrejeni organizaciji.");
        }
        else if (!access.IsOwner)
        {
            return Forbidden("Organizacijo na najvišji ravni lahko ustvari samo lastnik.");
        }

        if (await db.Organizations.AnyAsync(o => o.Slug == slug, ct))
        {
            return Problem(409, $"Organizacija s slugom '{slug}' že obstaja.");
        }

        var organization = new Organization { Slug = slug!, Name = input.Name.Trim(), ParentId = input.ParentId };
        organization.SetFields(input.Fields ?? []);
        db.Organizations.Add(organization);
        db.AddAudit(Actor(access), "organization.create", "Organization", organization.Id, organization.Id, $"Created organization {organization.Name} ({slug})");
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return Results.Created($"/api/portal/organizations/{organization.Id}", new { organization.Id });
    }

    private static async Task<IResult> UpdateOrganization(Guid id, OrganizationInput input, HttpContext http, SignetMailDbContext db, SignatureConfigCache cache, CancellationToken ct)
    {
        var access = Access(http);
        var organization = await db.Organizations.FindAsync([id], ct);
        if (organization is null) return Problem(404, "Organizacija ne obstaja.");
        if (access.RoleForOrganization(id) < PortalRole.Admin) return Forbidden("Za urejanje organizacije potrebujete vlogo Admin.");
        if (string.IsNullOrWhiteSpace(input.Name)) return Problem(400, "Ime je obvezno.");

        if (input.ParentId != organization.ParentId)
        {
            if (input.ParentId is { } newParent)
            {
                if (access.Tree.Find(newParent) is null) return Problem(404, "Nova nadrejena organizacija ne obstaja.");
                if (access.Tree.SelfAndDescendants(id).Contains(newParent)) return Problem(400, "Organizacije ne morete premakniti pod samo sebe ali svojega potomca.");
                if (access.RoleForOrganization(newParent) < PortalRole.Admin) return Forbidden("Za premik potrebujete vlogo Admin tudi na novi nadrejeni organizaciji.");
            }
            else if (!access.IsOwner)
            {
                return Forbidden("Na najvišjo raven lahko organizacijo premakne samo lastnik.");
            }

            organization.ParentId = input.ParentId;
        }

        organization.Name = input.Name.Trim();
        if (input.Fields is not null)
        {
            organization.SetFields(input.Fields);
        }

        organization.UpdatedUtc = DateTime.UtcNow;
        db.AddAudit(Actor(access), "organization.update", "Organization", id, id, $"Updated organization {organization.Name}");
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return Results.NoContent();
    }

    /// <summary>
    /// Nalaganje logotipa: telo zahteve je slika (Content-Type image/*), ne obrazec. Vrsta, ki ni "simple request",
    /// sproži CORS preflight, zato je ni mogoče zlorabiti prek tujega obrazca (CSRF) z Negotiate prijavo.
    /// </summary>
    private static async Task<IResult> UploadLogo(
        Guid id, HttpContext http, SignetMailDbContext db, Microsoft.Extensions.Options.IOptions<SignetMailOptions> options,
        IHostEnvironment environment, CancellationToken ct)
    {
        var access = Access(http);
        var organization = await db.Organizations.FindAsync([id], ct);
        if (organization is null) return Problem(404, "Organizacija ne obstaja.");
        if (access.RoleForOrganization(id) < PortalRole.Admin) return Forbidden("Za nalaganje logotipa potrebujete vlogo Admin.");

        if (http.Request.ContentType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) != true)
        {
            return Problem(415, "Pošljite sliko (Content-Type image/png, image/jpeg ali image/gif).");
        }

        if (http.Request.ContentLength > LogoUploads.MaxBytes)
        {
            return Problem(413, "Slika je prevelika (največ 1 MB).");
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await http.Request.Body.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > LogoUploads.MaxBytes) return Problem(413, "Slika je prevelika (največ 1 MB).");
        }

        var data = buffer.ToArray();
        if (LogoUploads.Detect(data) is not { } kind)
        {
            return Problem(415, "Podprti so samo PNG, JPEG in GIF.");
        }

        var name = await LogoUploads.SaveAsync(LogoUploads.Directory(options, environment), data, kind.Extension, ct);
        await RememberImageAsync(db, name, $"{organization.Name} logo", "logo", data.Length, Actor(access), ct);
        db.AddAudit(Actor(access), "organization.logo", "Organization", id, id, $"Uploaded logo for {organization.Name} ({name})");
        await db.SaveChangesAsync(ct);

        var url = $"{Addin.AddinEndpoints.PublicBaseUrl(http, options.Value)}{LogoUploads.RoutePrefix}{name}";
        return Results.Ok(new { url });
    }

    private static async Task<IResult> DeleteOrganization(Guid id, HttpContext http, SignetMailDbContext db, SignatureConfigCache cache, CancellationToken ct)
    {
        var access = Access(http);
        var organization = await db.Organizations.FindAsync([id], ct);
        if (organization is null) return Problem(404, "Organizacija ne obstaja.");

        var allowed = organization.ParentId is { } parent ? access.RoleForOrganization(parent) >= PortalRole.Admin : access.IsOwner;
        if (!allowed) return Forbidden("Organizacijo lahko izbriše admin nadrejene organizacije (ali lastnik).");

        if (await db.Organizations.AnyAsync(o => o.ParentId == id, ct)
            || await db.Templates.AnyAsync(t => t.OrganizationId == id, ct)
            || await db.Rules.AnyAsync(r => r.OrganizationId == id, ct))
        {
            return Problem(409, "Organizacija ni prazna: najprej odstranite podrejene organizacije, podpise in pravila.");
        }

        db.RoleAssignments.RemoveRange(db.RoleAssignments.Where(a => a.ScopeType == ScopeType.Organization && a.ScopeId == id));
        db.Organizations.Remove(organization);
        db.AddAudit(Actor(access), "organization.delete", "Organization", id, organization.ParentId, $"Deleted organization {organization.Name}");
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return Results.NoContent();
    }

    // ---------------------------------------------------------------- podpisi

    private static async Task<IResult> ListTemplates(Guid id, HttpContext http, SignetMailDbContext db, CancellationToken ct)
    {
        var access = Access(http);
        if (access.Tree.Find(id) is null) return Problem(404, "Organizacija ne obstaja.");

        var templates = await db.Templates.AsNoTracking().Where(t => t.OrganizationId == id).ToListAsync(ct);
        var result = templates
            .Where(t => access.RoleForTemplate(t.Id) >= PortalRole.Viewer)
            .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(t => ToSummary(t, access))
            .ToList();
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateTemplate(Guid id, TemplateCreateInput input, HttpContext http, SignetMailDbContext db, CancellationToken ct)
    {
        var access = Access(http);
        if (access.Tree.Find(id) is null) return Problem(404, "Organizacija ne obstaja.");
        if (access.RoleForOrganization(id) < PortalRole.Editor) return Forbidden("Za nov podpis potrebujete vlogo Editor na organizaciji.");

        var slug = input.Slug?.Trim().ToLowerInvariant();
        if (!IsValidSlug(slug)) return Problem(400, "Slug: 2–63 znakov, male črke, številke in vezaji (npr. \"dem-slovensko\").");
        if (string.IsNullOrWhiteSpace(input.Name)) return Problem(400, "Ime je obvezno.");
        if (await db.Templates.AnyAsync(t => t.Slug == slug, ct)) return Problem(409, $"Podpis s slugom '{slug}' že obstaja.");

        var template = new SignatureTemplate
        {
            OrganizationId = id,
            Slug = slug!,
            Name = input.Name.Trim(),
            Description = input.Description,
            NewHtml = StarterHtml,
            NewText = StarterText,
            UpdatedBy = Actor(access),
        };

        if (input.CopyFromTemplateId is { } sourceId)
        {
            var source = await db.Templates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == sourceId, ct);
            if (source is null) return Problem(404, "Podpis za kopiranje ne obstaja.");
            if (access.RoleForTemplate(sourceId) < PortalRole.Viewer) return Forbidden("Podpisa za kopiranje ne smete videti.");
            template.NewHtml = source.NewHtml;
            template.NewText = source.NewText;
            template.ReplyHtml = source.ReplyHtml;
            template.ReplyText = source.ReplyText;
        }

        db.Templates.Add(template);
        db.AddAudit(Actor(access), "template.create", "Template", template.Id, id, $"Created signature {template.Name} ({slug})");
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/portal/templates/{template.Id}", new { template.Id });
    }

    private static async Task<IResult> GetTemplate(Guid id, HttpContext http, SignetMailDbContext db, CancellationToken ct)
    {
        var access = Access(http);
        var t = await db.Templates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return Problem(404, "Podpis ne obstaja.");
        if (access.RoleForTemplate(id) < PortalRole.Viewer) return Forbidden();
        return Results.Ok(new TemplateDto(ToSummary(t, access), t.NewHtml, t.NewText, t.ReplyHtml, t.ReplyText));
    }

    private static async Task<IResult> UpdateTemplate(Guid id, TemplateUpdateInput input, HttpContext http, SignetMailDbContext db, LiquidSignatureRenderer renderer, CancellationToken ct)
    {
        var access = Access(http);
        var t = await db.Templates.FindAsync([id], ct);
        if (t is null) return Problem(404, "Podpis ne obstaja.");
        if (access.RoleForTemplate(id) < PortalRole.Editor) return Forbidden("Za urejanje potrebujete vlogo Editor.");
        if (string.IsNullOrWhiteSpace(input.Name)) return Problem(400, "Ime je obvezno.");
        if (ValidateTemplate(renderer, t.Slug, input.NewHtml, input.NewText, input.ReplyHtml, input.ReplyText) is { } invalid) return invalid;
        if (CheckHtmlSafe(input.NewHtml, input.ReplyHtml) is { } unsafeHtml) return unsafeHtml;

        t.Name = input.Name.Trim();
        t.Description = input.Description;
        t.NewHtml = input.NewHtml;
        t.NewText = input.NewText;
        t.ReplyHtml = string.IsNullOrWhiteSpace(input.ReplyHtml) ? null : input.ReplyHtml;
        t.ReplyText = string.IsNullOrWhiteSpace(input.ReplyText) ? null : input.ReplyText;
        t.HasUnpublishedChanges = true;
        t.ReviewRequested = false;
        t.ReviewRequestedBy = null;
        t.UpdatedUtc = DateTime.UtcNow;
        t.UpdatedBy = Actor(access);
        db.AddAudit(Actor(access), "template.update", "Template", id, t.OrganizationId, $"Saved draft of signature {t.Name}");
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToSummary(t, access));
    }

    private static async Task<IResult> DeleteTemplate(Guid id, HttpContext http, SignetMailDbContext db, SignatureConfigCache cache, CancellationToken ct)
    {
        var access = Access(http);
        var t = await db.Templates.FindAsync([id], ct);
        if (t is null) return Problem(404, "Podpis ne obstaja.");
        if (access.RoleForTemplate(id) < PortalRole.Admin) return Forbidden("Za brisanje potrebujete vlogo Admin.");
        if (await db.Rules.AnyAsync(r => r.TemplateId == id, ct)) return Problem(409, "Podpis uporablja vsaj eno pravilo; najprej odstranite pravila.");

        db.TemplateVersions.RemoveRange(db.TemplateVersions.Where(v => v.TemplateId == id));
        db.RoleAssignments.RemoveRange(db.RoleAssignments.Where(a => a.ScopeType == ScopeType.Template && a.ScopeId == id));
        db.Templates.Remove(t);
        db.AddAudit(Actor(access), "template.delete", "Template", id, t.OrganizationId, $"Deleted signature {t.Name}");
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return Results.NoContent();
    }

    private static async Task<IResult> SubmitTemplate(Guid id, HttpContext http, SignetMailDbContext db, CancellationToken ct)
    {
        var access = Access(http);
        var t = await db.Templates.FindAsync([id], ct);
        if (t is null) return Problem(404, "Podpis ne obstaja.");
        if (access.RoleForTemplate(id) < PortalRole.Editor) return Forbidden();
        if (!t.HasUnpublishedChanges) return Problem(409, "Osnutek je enak objavljeni verziji; ni česa pregledati.");

        t.ReviewRequested = true;
        t.ReviewRequestedBy = Actor(access);
        db.AddAudit(Actor(access), "template.submit", "Template", id, t.OrganizationId, $"Signature {t.Name} submitted for review");
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToSummary(t, access));
    }

    private static async Task<IResult> PublishTemplate(Guid id, PublishInput? input, HttpContext http, SignetMailDbContext db, LiquidSignatureRenderer renderer, SignatureConfigCache cache, CancellationToken ct)
    {
        var access = Access(http);
        var t = await db.Templates.FindAsync([id], ct);
        if (t is null) return Problem(404, "Podpis ne obstaja.");
        if (access.RoleForTemplate(id) < PortalRole.Admin) return Forbidden("Objaviti sme samo Admin; urednik osnutek pošlje v pregled.");
        if (ValidateTemplate(renderer, t.Slug, t.NewHtml, t.NewText, t.ReplyHtml, t.ReplyText) is { } invalid) return invalid;

        var next = (await db.TemplateVersions.Where(v => v.TemplateId == id).MaxAsync(v => (int?)v.Version, ct) ?? 0) + 1;
        db.TemplateVersions.Add(new TemplateVersion
        {
            TemplateId = id,
            Version = next,
            NewHtml = t.NewHtml,
            NewText = t.NewText,
            ReplyHtml = t.ReplyHtml,
            ReplyText = t.ReplyText,
            Comment = string.IsNullOrWhiteSpace(input?.Comment) ? null : input.Comment.Trim(),
            PublishedBy = Actor(access),
        });

        t.PublishedVersion = next;
        t.Status = TemplateStatus.Live;
        t.HasUnpublishedChanges = false;
        t.ReviewRequested = false;
        t.ReviewRequestedBy = null;
        t.UpdatedUtc = DateTime.UtcNow;
        db.AddAudit(Actor(access), "template.publish", "Template", id, t.OrganizationId,
            $"Published version {next} of signature {t.Name}" + (input?.Comment is { Length: > 0 } c ? $": {c}" : ""));
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return Results.Ok(ToSummary(t, access));
    }

    private static async Task<IResult> DisableTemplate(Guid id, HttpContext http, SignetMailDbContext db, SignatureConfigCache cache, CancellationToken ct) =>
        await SetStatus(id, TemplateStatus.Live, TemplateStatus.Disabled, "template.disable", "disabled", http, db, cache, ct);

    private static async Task<IResult> EnableTemplate(Guid id, HttpContext http, SignetMailDbContext db, SignatureConfigCache cache, CancellationToken ct) =>
        await SetStatus(id, TemplateStatus.Disabled, TemplateStatus.Live, "template.enable", "re-enabled", http, db, cache, ct);

    private static async Task<IResult> SetStatus(Guid id, TemplateStatus from, TemplateStatus to, string action, string verb, HttpContext http, SignetMailDbContext db, SignatureConfigCache cache, CancellationToken ct)
    {
        var access = Access(http);
        var t = await db.Templates.FindAsync([id], ct);
        if (t is null) return Problem(404, "Podpis ne obstaja.");
        if (access.RoleForTemplate(id) < PortalRole.Admin) return Forbidden("Za to potrebujete vlogo Admin.");
        if (t.Status != from || t.PublishedVersion is null) return Problem(409, $"Podpis je v stanju {t.Status}.");

        t.Status = to;
        t.UpdatedUtc = DateTime.UtcNow;
        db.AddAudit(Actor(access), action, "Template", id, t.OrganizationId, $"Signature {t.Name} {verb}");
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return Results.Ok(ToSummary(t, access));
    }

    private static async Task<IResult> ListVersions(Guid id, HttpContext http, SignetMailDbContext db, CancellationToken ct)
    {
        var access = Access(http);
        var t = await db.Templates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return Problem(404, "Podpis ne obstaja.");
        if (access.RoleForTemplate(id) < PortalRole.Viewer) return Forbidden();

        var versions = await db.TemplateVersions.AsNoTracking().Where(v => v.TemplateId == id).OrderByDescending(v => v.Version).ToListAsync(ct);
        return Results.Ok(versions.Select(v => new VersionDto(v.Version, v.Comment, v.PublishedUtc, v.PublishedBy,
            t.Status == TemplateStatus.Live && v.Version == t.PublishedVersion)));
    }

    private static async Task<IResult> RestoreVersion(Guid id, int version, HttpContext http, SignetMailDbContext db, CancellationToken ct)
    {
        var access = Access(http);
        var t = await db.Templates.FindAsync([id], ct);
        if (t is null) return Problem(404, "Podpis ne obstaja.");
        if (access.RoleForTemplate(id) < PortalRole.Editor) return Forbidden();
        var v = await db.TemplateVersions.AsNoTracking().FirstOrDefaultAsync(x => x.TemplateId == id && x.Version == version, ct);
        if (v is null) return Problem(404, $"Verzija {version} ne obstaja.");

        t.NewHtml = v.NewHtml;
        t.NewText = v.NewText;
        t.ReplyHtml = v.ReplyHtml;
        t.ReplyText = v.ReplyText;
        t.HasUnpublishedChanges = t.PublishedVersion != version;
        t.ReviewRequested = false;
        t.ReviewRequestedBy = null;
        t.UpdatedUtc = DateTime.UtcNow;
        t.UpdatedBy = Actor(access);
        db.AddAudit(Actor(access), "template.restore", "Template", id, t.OrganizationId, $"Restored version {version} of signature {t.Name} as a draft");
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToSummary(t, access));
    }

    private static async Task<IResult> PreviewTemplate(
        Guid id, PreviewInput input, HttpContext http, SignetMailDbContext db, LiquidSignatureRenderer renderer, UserDirectory directory, CancellationToken ct)
    {
        var access = Access(http);
        var t = await db.Templates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return Problem(404, "Podpis ne obstaja.");
        if (access.RoleForTemplate(id) < PortalRole.Viewer) return Forbidden();

        var live = input.Content is null && string.Equals(input.Source, "live", StringComparison.OrdinalIgnoreCase);
        if (live && input.Version is null && t.PublishedVersion is null)
        {
            return Problem(404, "Podpis še ni objavljen.");
        }

        SignatureTemplateSource source;
        var wanted = input.Content is null ? input.Version ?? (live ? t.PublishedVersion : null) : null;
        if (input.Content is { } content)
        {
            source = new SignatureTemplateSource
            {
                Id = t.Slug,
                NewHtml = content.NewHtml ?? "",
                NewText = content.NewText ?? "",
                ReplyHtml = string.IsNullOrWhiteSpace(content.ReplyHtml) ? null : content.ReplyHtml,
                ReplyText = string.IsNullOrWhiteSpace(content.ReplyText) ? null : content.ReplyText,
            };
        }
        else if (wanted is { } versionNumber)
        {
            var v = await db.TemplateVersions.AsNoTracking().FirstOrDefaultAsync(x => x.TemplateId == id && x.Version == versionNumber, ct);
            if (v is null) return Problem(404, "Verzija ne obstaja (podpis morda še ni objavljen).");
            source = new SignatureTemplateSource { Id = t.Slug, NewHtml = v.NewHtml, NewText = v.NewText, ReplyHtml = v.ReplyHtml, ReplyText = v.ReplyText };
        }
        else
        {
            source = new SignatureTemplateSource { Id = t.Slug, NewHtml = t.NewHtml, NewText = t.NewText, ReplyHtml = t.ReplyHtml, ReplyText = t.ReplyText };
        }

        var organizationId = input.OrganizationId ?? t.OrganizationId;
        var organization = access.Tree.Find(organizationId);
        if (organization is null) return Problem(404, "Organizacija ne obstaja.");
        if (!access.VisibleOrganizations().Contains(organizationId)) return Forbidden();

        UserProfile user;
        if (!string.IsNullOrWhiteSpace(input.Upn))
        {
            var found = directory.FindByUpn(input.Upn.Trim());
            if (found is null) return Problem(404, $"Uporabnika {input.Upn} ni v imeniku.");
            user = found;
        }
        else
        {
            user = directory.FindByUpn(access.User.Upn) ?? SampleUser(access.User);
        }

        // Preizkus "kaj, če oseba nima telefona, funkcije …": izbrani izbirni podatki se skrijejo, da se vidijo pogojni deli {% if %}.
        if (input.HideOptional)
        {
            user = user with
            {
                JobTitle = null, Department = null, CompanyName = null, OfficeLocation = null,
                MobilePhone = null, BusinessPhone = null, Extensions = new Dictionary<string, string>(),
            };
        }

        try
        {
            var rendered = await renderer.RenderAsync(renderer.Compile(source), input.Kind, user, access.Tree.EffectiveFields(organizationId));
            return Results.Ok(new PreviewDto(rendered.Html, rendered.Text, rendered.Hash, user.UserPrincipalName, user.DisplayName, organization.Name));
        }
        catch (TemplateCompilationException ex)
        {
            return Problem(400, ex.Message);
        }
    }

    /// <summary>
    /// Uvoz obstoječega podpisa (Outlook, CodeTwo, Signature 365 …): HTML se očisti, podatki vzorčne osebe in organizacije
    /// postanejo spremenljivke. Nič se ne shrani — ustvarjanje osnutka je ločen korak z običajnimi pravicami in revizijo.
    /// </summary>
    private static async Task<IResult> ImportSignature(ImportInput input, HttpContext http, UserDirectory directory, LiquidSignatureRenderer renderer, CancellationToken ct)
    {
        var access = Access(http);
        var organization = access.Tree.Find(input.OrganizationId);
        if (organization is null) return Problem(404, "Organization does not exist.");
        if (access.RoleForOrganization(input.OrganizationId) < PortalRole.Editor) return Forbidden("Importing a signature requires the Editor role on the organization.");
        if (string.IsNullOrWhiteSpace(input.Html)) return Problem(400, "Paste the HTML of the existing signature.");
        if (input.Html.Length > HtmlParser.MaxLength) return Problem(413, $"Signature HTML is too long (max {HtmlParser.MaxLength / 1024} KB).");

        UserProfile user;
        if (!string.IsNullOrWhiteSpace(input.SampleUpn))
        {
            var found = directory.FindByUpn(input.SampleUpn.Trim());
            if (found is null) return Problem(404, $"User {input.SampleUpn} is not in the directory.");
            user = found;
        }
        else
        {
            user = directory.FindByUpn(access.User.Upn) ?? SampleUser(access.User);
        }

        var fields = access.Tree.EffectiveFields(input.OrganizationId);
        var result = SignatureImporter.Convert(input.Html, user, fields);

        try
        {
            var compiled = renderer.Compile(new SignatureTemplateSource { Id = "import", NewHtml = result.Html, NewText = result.Text });
            var rendered = await renderer.RenderAsync(compiled, SignatureKind.New, user, fields);
            return Results.Ok(new ImportDto(
                result.Html, result.Text, rendered.Html, rendered.Text, user.UserPrincipalName, user.DisplayName,
                result.Replacements.Select(r => new ImportReplacementDto(r.Variable, r.Source, r.Count)).ToList(),
                result.Notes.Select(n => new ImportNoteDto(n.Code, n.Detail)).ToList()));
        }
        catch (TemplateCompilationException ex)
        {
            return Problem(422, "The pasted signature contains Liquid code that cannot be compiled: " + ex.Message);
        }
    }

    /// <summary>Vzorčni uporabnik za predogled, če prijavljene osebe ni v imeniku.</summary>
    private static UserProfile SampleUser(PortalUser user) => new()
    {
        Id = "preview",
        UserPrincipalName = user.Upn,
        DisplayName = user.DisplayName,
        JobTitle = "Funkcija",
        Department = "Oddelek",
        Mail = user.Upn,
        BusinessPhone = "+386 1 000 00 00",
        MobilePhone = "+386 40 000 000",
    };

    // ---------------------------------------------------------------- pravila

    private static async Task<IResult> ListRules(HttpContext http, SignetMailDbContext db, TimeProvider time, CancellationToken ct)
    {
        var access = Access(http);
        var now = time.GetUtcNow();
        var visible = access.VisibleOrganizations();
        var rules = await db.Rules.AsNoTracking().OrderBy(r => r.Priority).ThenBy(r => r.CreatedUtc).ToListAsync(ct);
        var templateNames = await db.Templates.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        var result = rules
            .Where(r => visible.Contains(r.OrganizationId) && access.RoleForOrganization(r.OrganizationId) >= PortalRole.Viewer)
            .Select(r => new RuleDto(
                r.Id, r.OrganizationId, access.Tree.Find(r.OrganizationId)?.Name ?? "?", r.TemplateId,
                templateNames.GetValueOrDefault(r.TemplateId, "?"), r.Priority, r.Enabled, r.Description,
                r.Department, r.CompanyName, r.UpnSuffix, access.RoleForOrganization(r.OrganizationId) >= PortalRole.Admin,
                RuleSchedule.AsUtc(r.StartsUtc), RuleSchedule.AsUtc(r.EndsUtc), RuleSchedule.StateOf(r, now),
                Audience.ReadPeople(r.PeopleJson), Audience.ReadGroups(r.GroupsJson)))
            .ToList();
        return Results.Ok(result);
    }

    private static async Task<IResult?> ValidateRule(Guid organizationId, RuleInput input, AccessContext access, SignetMailDbContext db, CancellationToken ct)
    {
        if (Audience.Validate(input.People, input.Groups) is { } invalidAudience) return Problem(400, invalidAudience);
        var template = await db.Templates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == input.TemplateId, ct);
        if (template is null) return Problem(404, "Podpis ne obstaja.");
        if (!access.Tree.IsSelfOrAncestor(template.OrganizationId, organizationId))
        {
            return Problem(400, "Pravilo lahko uporabi samo podpis iz iste ali nadrejene organizacije.");
        }

        return null;
    }

    private static async Task<IResult> CreateRule(Guid id, RuleInput input, HttpContext http, SignetMailDbContext db, SignatureConfigCache cache, GroupMembershipService membership, TimeProvider time, CancellationToken ct)
    {
        var access = Access(http);
        if (access.Tree.Find(id) is null) return Problem(404, "Organizacija ne obstaja.");
        if (access.RoleForOrganization(id) < PortalRole.Admin) return Forbidden("Pravila ureja Admin organizacije.");
        if (await ValidateRule(id, input, access, db, ct) is { } invalid) return invalid;
        if (RuleSchedule.Validate(input.StartsUtc, input.EndsUtc, input.Enabled, time.GetUtcNow()) is { } badWindow) return Problem(400, badWindow);

        var priority = input.Priority ?? ((await db.Rules.MaxAsync(r => (int?)r.Priority, ct) ?? 0) + 10);
        var rule = new AssignmentRule
        {
            OrganizationId = id,
            TemplateId = input.TemplateId,
            Priority = priority,
            Enabled = input.Enabled,
            Description = input.Description,
            Department = Blank(input.Department),
            CompanyName = Blank(input.CompanyName),
            UpnSuffix = Blank(input.UpnSuffix),
            PeopleJson = Audience.WritePeople(input.People),
            GroupsJson = Audience.WriteGroups(input.Groups),
            StartsUtc = RuleSchedule.AsUtc(input.StartsUtc),
            EndsUtc = RuleSchedule.AsUtc(input.EndsUtc),
        };
        db.Rules.Add(rule);
        db.AddAudit(Actor(access), "rule.create", "Rule", rule.Id, id, $"New rule (priority {priority}){AudienceSummary(rule.PeopleJson, rule.GroupsJson)}{ScheduleSummary(rule)}");
        await db.SaveChangesAsync(ct);
        await membership.RefreshAsync(ct);
        cache.Invalidate();
        return Results.Created($"/api/portal/rules/{rule.Id}", new { rule.Id });
    }

    private static async Task<IResult> UpdateRule(Guid id, RuleInput input, HttpContext http, SignetMailDbContext db, SignatureConfigCache cache, GroupMembershipService membership, TimeProvider time, CancellationToken ct)
    {
        var access = Access(http);
        var rule = await db.Rules.FindAsync([id], ct);
        if (rule is null) return Problem(404, "Pravilo ne obstaja.");
        if (access.RoleForOrganization(rule.OrganizationId) < PortalRole.Admin) return Forbidden("Pravila ureja Admin organizacije.");
        if (await ValidateRule(rule.OrganizationId, input, access, db, ct) is { } invalid) return invalid;
        if (RuleSchedule.Validate(input.StartsUtc, input.EndsUtc, input.Enabled, time.GetUtcNow()) is { } badWindow) return Problem(400, badWindow);

        rule.TemplateId = input.TemplateId;
        rule.Priority = input.Priority ?? rule.Priority;
        rule.Enabled = input.Enabled;
        rule.Description = input.Description;
        rule.Department = Blank(input.Department);
        rule.CompanyName = Blank(input.CompanyName);
        rule.UpnSuffix = Blank(input.UpnSuffix);
        rule.PeopleJson = Audience.WritePeople(input.People);
        rule.GroupsJson = Audience.WriteGroups(input.Groups);
        rule.StartsUtc = RuleSchedule.AsUtc(input.StartsUtc);
        rule.EndsUtc = RuleSchedule.AsUtc(input.EndsUtc);
        db.AddAudit(Actor(access), "rule.update", "Rule", id, rule.OrganizationId, $"Updated rule (priority {rule.Priority}){AudienceSummary(rule.PeopleJson, rule.GroupsJson)}{ScheduleSummary(rule)}");
        await db.SaveChangesAsync(ct);
        await membership.RefreshAsync(ct);
        cache.Invalidate();
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteRule(Guid id, HttpContext http, SignetMailDbContext db, SignatureConfigCache cache, CancellationToken ct)
    {
        var access = Access(http);
        var rule = await db.Rules.FindAsync([id], ct);
        if (rule is null) return Problem(404, "Pravilo ne obstaja.");
        if (access.RoleForOrganization(rule.OrganizationId) < PortalRole.Admin) return Forbidden("Pravila ureja Admin organizacije.");

        db.Rules.Remove(rule);
        db.AddAudit(Actor(access), "rule.delete", "Rule", id, rule.OrganizationId, $"Deleted rule (priority {rule.Priority})");
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return Results.NoContent();
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Kratek opis imenovanih oseb in skupin za revizijsko sled, npr. ", for 2 groups and 1 person".</summary>
    internal static string AudienceSummary(string? peopleJson, string? groupsJson)
    {
        var people = Audience.ReadPeople(peopleJson).Count;
        var groups = Audience.ReadGroups(groupsJson).Count;
        if (people == 0 && groups == 0) return "";
        var parts = new List<string>();
        if (groups > 0) parts.Add($"{groups} group{(groups == 1 ? "" : "s")}");
        if (people > 0) parts.Add($"{people} {(people == 1 ? "person" : "people")}");
        return ", for " + string.Join(" and ", parts);
    }

    private static string ScheduleSummary(AssignmentRule rule) =>
        rule.StartsUtc is null && rule.EndsUtc is null
            ? ""
            : $", valid {(rule.StartsUtc is { } s ? $"from {s:yyyy-MM-dd HH:mm} UTC" : "from the beginning")} {(rule.EndsUtc is { } e ? $"until {e:yyyy-MM-dd HH:mm} UTC" : "with no end")}";

    // ---------------------------------------------------------------- dostopi

    /// <summary>Kdo sme upravljati dostope na tem obsegu: globalno lastnik, sicer Admin obsega.</summary>
    private static bool CanManageAccess(AccessContext access, ScopeType scopeType, Guid? scopeId) =>
        scopeType == ScopeType.Global ? access.IsOwner : access.Can(PortalRole.Admin, scopeType, scopeId);

    private static async Task<IResult> ListAccess(ScopeType? scopeType, Guid? scopeId, HttpContext http, SignetMailDbContext db, CancellationToken ct)
    {
        var access = Access(http);
        var query = db.RoleAssignments.AsNoTracking();
        if (scopeType is null)
        {
            if (!access.IsOwner) return Forbidden("Vse dostope vidi samo lastnik; izberite organizacijo ali podpis.");
        }
        else
        {
            if (!CanManageAccess(access, scopeType.Value, scopeId)) return Forbidden("Dostope vidi Admin tega obsega.");
            query = query.Where(a => a.ScopeType == scopeType && a.ScopeId == scopeId);
        }

        var list = await query.OrderBy(a => a.Principal).ToListAsync(ct);
        return Results.Ok(list.Select(a => new AccessDto(a.Id, a.Principal, a.DisplayName, a.Role, a.ScopeType, a.ScopeId, a.CreatedUtc, a.CreatedBy)));
    }

    private static async Task<IResult> GrantAccess(AccessInput input, HttpContext http, SignetMailDbContext db, CancellationToken ct)
    {
        var access = Access(http);
        var principal = input.Principal?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(principal) || (!principal.Contains('@') && !Guid.TryParse(principal, out _)))
        {
            return Problem(400, "Oseba je UPN (ime@podjetje.si), Entra object id osebe ali object id varnostne skupine.");
        }

        if (input.Role is PortalRole.None) return Problem(400, "Izberite vlogo.");
        if (input.ScopeType == ScopeType.Global && input.ScopeId is not null) return Problem(400, "Globalna vloga nima obsega.");
        if (input.ScopeType != ScopeType.Global && input.ScopeId is null) return Problem(400, "Izberite organizacijo ali podpis.");
        if (input.Role == PortalRole.Owner && input.ScopeType != ScopeType.Global) return Problem(400, "Vloga Owner obstaja samo globalno.");

        switch (input.ScopeType)
        {
            case ScopeType.Organization when access.Tree.Find(input.ScopeId!.Value) is null:
                return Problem(404, "Organizacija ne obstaja.");
            case ScopeType.Template when !await db.Templates.AnyAsync(t => t.Id == input.ScopeId, ct):
                return Problem(404, "Podpis ne obstaja.");
        }

        if (!CanManageAccess(access, input.ScopeType, input.ScopeId)) return Forbidden("Dostope na tem obsegu dodeljuje Admin (globalno lastnik).");

        var existing = await db.RoleAssignments.FirstOrDefaultAsync(
            a => a.Principal == principal && a.ScopeType == input.ScopeType && a.ScopeId == input.ScopeId, ct);
        if (existing is null)
        {
            existing = new RoleAssignment
            {
                Principal = principal,
                ScopeType = input.ScopeType,
                ScopeId = input.ScopeId,
                CreatedBy = Actor(access),
            };
            db.RoleAssignments.Add(existing);
        }

        existing.Role = input.Role;
        existing.DisplayName = string.IsNullOrWhiteSpace(input.DisplayName) ? existing.DisplayName : input.DisplayName.Trim();
        db.AddAudit(Actor(access), "access.grant", "RoleAssignment", existing.Id, OrganizationOfScope(access, input.ScopeType, input.ScopeId, db),
            $"{principal}: {input.Role} ({input.ScopeType})");
        await db.SaveChangesAsync(ct);
        return Results.Ok(new AccessDto(existing.Id, existing.Principal, existing.DisplayName, existing.Role, existing.ScopeType, existing.ScopeId, existing.CreatedUtc, existing.CreatedBy));
    }

    private static async Task<IResult> RevokeAccess(Guid id, HttpContext http, SignetMailDbContext db, CancellationToken ct)
    {
        var access = Access(http);
        var assignment = await db.RoleAssignments.FindAsync([id], ct);
        if (assignment is null) return Problem(404, "Dostop ne obstaja.");
        if (!CanManageAccess(access, assignment.ScopeType, assignment.ScopeId)) return Forbidden();

        if (assignment is { ScopeType: ScopeType.Global, Role: PortalRole.Owner }
            && await db.RoleAssignments.CountAsync(a => a.ScopeType == ScopeType.Global && a.Role == PortalRole.Owner, ct) <= 1)
        {
            return Problem(409, "Zadnjega lastnika ni mogoče odstraniti.");
        }

        db.RoleAssignments.Remove(assignment);
        db.AddAudit(Actor(access), "access.revoke", "RoleAssignment", id, OrganizationOfScope(access, assignment.ScopeType, assignment.ScopeId, db),
            $"{assignment.Principal}: revoked role {assignment.Role} ({assignment.ScopeType})");
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static Guid? OrganizationOfScope(AccessContext access, ScopeType scopeType, Guid? scopeId, SignetMailDbContext db) => scopeType switch
    {
        ScopeType.Organization => scopeId,
        ScopeType.Template => db.Templates.Where(t => t.Id == scopeId).Select(t => (Guid?)t.OrganizationId).FirstOrDefault(),
        _ => null,
    };

    // ---------------------------------------------------------------- imenik, razlaga, revizija

    private static IResult SearchDirectory(string? q, int? take, HttpContext http, UserDirectory directory)
    {
        var access = Access(http);
        if (!access.HasAnyRole) return Forbidden();

        var term = q?.Trim() ?? "";
        var result = directory.All
            .Where(u => term.Length == 0
                        || u.DisplayName.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                        || u.UserPrincipalName.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || (u.Department?.Contains(term, StringComparison.CurrentCultureIgnoreCase) ?? false))
            .Take(Math.Clamp(take ?? 20, 1, 100))
            .Select(u => new DirectoryUserDto(u.UserPrincipalName, u.DisplayName, u.JobTitle, u.Department, u.CompanyName));
        return Results.Ok(result);
    }

    private static IResult SearchGroups(string? q, int? take, HttpContext http, UserDirectory directory)
    {
        var access = Access(http);
        if (!access.HasAnyRole) return Forbidden();

        var term = q?.Trim() ?? "";
        var groups = directory.Groups
            .Where(g => term.Length == 0 || g.DisplayName.Contains(term, StringComparison.CurrentCultureIgnoreCase))
            .Take(Math.Clamp(take ?? 20, 1, 100))
            .Select(g => new DirectoryGroupDto(g.Id, g.DisplayName))
            .ToList();
        return Results.Ok(new GroupListDto(groups, directory.GroupsError));
    }

    /// <summary>"Kateri podpis dobi ta oseba in zakaj" — za preverjanje pravil pred spremembo.</summary>
    private static async Task<IResult> Resolve(string upn, HttpContext http, UserDirectory directory, SignatureConfigCache cache, SignatureService signatures, SignetMailDbContext db, TimeProvider time, Microsoft.Extensions.Options.IOptions<SignetMailOptions> options, CancellationToken ct)
    {
        var access = Access(http);
        if (!access.HasAnyRole) return Forbidden();
        var user = directory.FindByUpn(upn?.Trim() ?? "");
        if (user is null) return Problem(404, $"Uporabnika {upn} ni v imeniku.");

        var snapshot = await cache.GetAsync(ct);
        var selection = SignatureService.Select(snapshot, user, time.GetUtcNow());
        if (selection is null)
        {
            return Results.Ok(new ResolveDto(user.UserPrincipalName, user.DisplayName, null, null, null, null, null,
                "Nobeno pravilo z objavljenim podpisom se ne ujema — oseba nima podpisa."));
        }

        var rendered = await signatures.RenderAsync(user, SignatureKind.New, publicBaseUrl: Addin.AddinEndpoints.PublicBaseUrl(http, options.Value), cancellationToken: ct);
        var organization = access.Tree.All.FirstOrDefault(o => o.Slug == selection.OrganizationId);
        var reply = await signatures.RenderAsync(user, SignatureKind.Reply, publicBaseUrl: Addin.AddinEndpoints.PublicBaseUrl(http, options.Value), cancellationToken: ct);
        var templateName = await db.Templates.AsNoTracking().Where(t => t.Slug == selection.TemplateId).Select(t => t.Name).FirstOrDefaultAsync(ct);

        // Sled: katero pravilo je izbralo podpis in katera kampanja doda pasico (kot pri S365 "Rule / Signature / Campaign").
        string? ruleName = null;
        int? rulePriority = null;
        if (Guid.TryParse(selection.RuleId, out var ruleId)
            && await db.Rules.AsNoTracking().FirstOrDefaultAsync(r => r.Id == ruleId, ct) is { } rule)
        {
            ruleName = string.IsNullOrWhiteSpace(rule.Description) ? null : rule.Description;
            rulePriority = rule.Priority;
        }

        var campaign = CampaignSelector.Select(user, snapshot.Campaigns, SignatureKind.New, time.GetUtcNow());
        return Results.Ok(new ResolveDto(user.UserPrincipalName, user.DisplayName, selection.TemplateId, templateName ?? selection.TemplateId,
            selection.OrganizationId, organization?.Name, rendered.Html, null, ruleName, rulePriority, campaign?.Name,
            reply.Html == rendered.Html ? null : reply.Html));
    }

    private static async Task<IResult> ListAudit(Guid? organizationId, int? take, HttpContext http, SignetMailDbContext db, CancellationToken ct)
    {
        var access = Access(http);
        var query = db.Audit.AsNoTracking();

        if (organizationId is { } orgId)
        {
            if (access.RoleForOrganization(orgId) < PortalRole.Admin) return Forbidden("Revizijsko sled vidi Admin organizacije.");
            var scope = access.Tree.SelfAndDescendants(orgId).ToList();
            query = query.Where(a => a.OrganizationId != null && scope.Contains(a.OrganizationId.Value));
        }
        else if (!access.IsOwner)
        {
            var administered = access.Tree.All.Where(o => access.RoleForOrganization(o.Id) >= PortalRole.Admin).Select(o => o.Id).ToList();
            if (administered.Count == 0) return Forbidden("Revizijsko sled vidi Admin organizacije.");
            query = query.Where(a => a.OrganizationId != null && administered.Contains(a.OrganizationId.Value));
        }

        var entries = await query.OrderByDescending(a => a.TimestampUtc).Take(Math.Clamp(take ?? 100, 1, 500)).ToListAsync(ct);
        return Results.Ok(entries.Select(a => new AuditDto(a.Id, a.TimestampUtc, a.Actor, a.Action, a.EntityType, a.EntityId, a.OrganizationId, a.Summary)));
    }
}
