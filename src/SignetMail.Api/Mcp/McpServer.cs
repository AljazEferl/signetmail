using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Data;
using SignetMail.Api.Licensing;
using SignetMail.Api.Portal;
using SignetMail.Api.Signatures;
using SignetMail.Api.Users;
using SignetMail.Core.Models;

namespace SignetMail.Api.Mcp;

/// <summary>
/// Strežnik MCP (Model Context Protocol), različica brez stanja: JSON-RPC 2.0 prek HTTP POST (Streamable HTTP).
/// Orodja so samo za branje; žeton je ustvaril Owner, zato vidijo celoten portal.
/// </summary>
public sealed class McpServer(
    SignetMailDbContext db,
    UserDirectory directory,
    SignatureService signatures,
    LicenseService license,
    TimeProvider time)
{
    public static readonly string[] SupportedVersions = ["2025-06-18", "2025-03-26", "2024-11-05"];

    private const int ParseError = -32700;
    private const int InvalidRequest = -32600;
    private const int MethodNotFound = -32601;
    private const int InvalidParams = -32602;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private const string Instructions =
        "SignetMail manages e-mail signatures for Microsoft 365 / Google Workspace organizations. "
        + "These tools are read-only: list organizations, signatures (Liquid templates), assignment rules and campaigns, "
        + "preview the signature a user would get, search the directory, read the audit log and the license state. "
        + "A signature is assigned to a user by the first matching enabled rule (by priority); rules outside their time window are skipped.";

    public static JsonObject Error(JsonNode? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id?.DeepClone(),
        ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
    };

    public static JsonObject ParseFailure() => Error(null, ParseError, "Parse error");

    /// <summary>Obdela eno sporočilo. Vrne null za obvestila (brez odgovora).</summary>
    public async Task<JsonObject?> HandleAsync(JsonNode? message, CancellationToken cancellationToken)
    {
        if (message is not JsonObject request
            || request["jsonrpc"] is not JsonValue version || !version.TryGetValue<string>(out var jsonrpc) || jsonrpc != "2.0")
        {
            return Error(null, InvalidRequest, "Invalid request");
        }

        var id = request["id"];
        var isNotification = id is null;
        var method = request["method"] is JsonValue m && m.TryGetValue<string>(out var methodName) ? methodName : null;

        if (method is null)
        {
            // Odgovor odjemalca na naše sporočilo (nimamo jih) ali nepopolna zahteva.
            return isNotification || request["result"] is not null || request["error"] is not null
                ? null
                : Error(id, InvalidRequest, "Missing method");
        }

        if (isNotification)
        {
            return null;
        }

        var parameters = request["params"] as JsonObject;
        try
        {
            JsonNode result = method switch
            {
                "initialize" => Initialize(parameters),
                "ping" => new JsonObject(),
                "tools/list" => new JsonObject { ["tools"] = ToolDefinitions() },
                "tools/call" => await CallToolAsync(parameters, cancellationToken),
                _ => throw new McpException(MethodNotFound, $"Method not found: {method}"),
            };
            return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id!.DeepClone(), ["result"] = result };
        }
        catch (McpException ex)
        {
            return Error(id, ex.Code, ex.Message);
        }
    }

    private static JsonObject Initialize(JsonObject? parameters)
    {
        var requested = parameters?["protocolVersion"] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        var version = requested is not null && SupportedVersions.Contains(requested) ? requested : SupportedVersions[0];
        return new JsonObject
        {
            ["protocolVersion"] = version,
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
            ["serverInfo"] = new JsonObject { ["name"] = "signetmail", ["title"] = "SignetMail", ["version"] = "1.0.0" },
            ["instructions"] = Instructions,
        };
    }

    // ---------------------------------------------------------------- orodja

    private sealed record Tool(string Name, string Title, string Description, JsonObject Schema);

    private static JsonObject Schema(JsonObject? properties = null, params string[] required)
    {
        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties ?? new JsonObject(), ["additionalProperties"] = false };
        if (required.Length > 0)
        {
            schema["required"] = new JsonArray(required.Select(r => (JsonNode?)JsonValue.Create(r)).ToArray());
        }

        return schema;
    }

    private static JsonObject Str(string description) => new() { ["type"] = "string", ["description"] = description };

    private static JsonObject Int(string description, int min, int max) =>
        new() { ["type"] = "integer", ["description"] = description, ["minimum"] = min, ["maximum"] = max };

    private static readonly Tool[] Tools =
    [
        new("list_organizations", "List organizations",
            "Organization tree (company, subsidiaries) with the fields available to templates as org.* (name, address, logoUrl, accentColor …).",
            Schema()),
        new("list_signatures", "List signatures",
            "Signature templates with status (Draft, Live, Disabled), published version and whether there are unpublished changes. Optionally for one organization.",
            Schema(new JsonObject { ["organization"] = Str("Organization slug, e.g. 'dem'. Omit for all.") })),
        new("get_signature", "Get signature source",
            "Liquid/HTML source of a signature: the current draft and the published version (new message and reply, HTML and text).",
            Schema(new JsonObject { ["slug"] = Str("Signature slug, e.g. 'default'.") }, "slug")),
        new("list_rules", "List assignment rules",
            "Rules that decide which signature a user gets, in evaluation order (priority). Includes criteria, time window and state (Active, Scheduled, Expired, Disabled).",
            Schema()),
        new("list_campaigns", "List campaigns",
            "Banner campaigns with schedule, approval state and totals (times inserted into signatures, clicks).",
            Schema()),
        new("search_users", "Search directory users",
            "Search the synced directory by name, e-mail/UPN, department or job title.",
            Schema(new JsonObject { ["query"] = Str("Text to search for."), ["limit"] = Int("Maximum results (default 10).", 1, 25) }, "query")),
        new("preview_signature", "Preview a user's signature",
            "Render the signature a user would get now (rules applied) or with a specific published signature. Not counted as an insertion.",
            Schema(new JsonObject
            {
                ["upn"] = Str("User principal name / e-mail of a directory user."),
                ["kind"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray(JsonValue.Create("new"), JsonValue.Create("reply")), ["description"] = "New message (default) or reply." },
                ["template"] = Str("Optional published signature slug to force instead of the rules."),
            }, "upn")),
        new("get_audit_log", "Read audit log",
            "Most recent changes made in the portal (who, when, what), newest first.",
            Schema(new JsonObject { ["limit"] = Int("Maximum entries (default 25).", 1, 100), ["action"] = Str("Optional action prefix, e.g. 'template' or 'rule'.") })),
        new("get_license_status", "License status",
            "License state, expiry and active-user count versus limit.",
            Schema()),
    ];

    private static JsonArray ToolDefinitions() =>
        new(Tools.Select(t => (JsonNode?)new JsonObject
        {
            ["name"] = t.Name,
            ["title"] = t.Title,
            ["description"] = t.Description,
            ["inputSchema"] = t.Schema.DeepClone(),
            ["annotations"] = new JsonObject { ["readOnlyHint"] = true, ["destructiveHint"] = false, ["idempotentHint"] = true, ["openWorldHint"] = false },
        }).ToArray());

    private async Task<JsonObject> CallToolAsync(JsonObject? parameters, CancellationToken ct)
    {
        var name = parameters?["name"] is JsonValue n && n.TryGetValue<string>(out var s) ? s : null;
        if (name is null || Tools.All(t => t.Name != name))
        {
            throw new McpException(InvalidParams, $"Unknown tool: {name}");
        }

        var args = parameters?["arguments"] as JsonObject ?? new JsonObject();
        try
        {
            object data = name switch
            {
                "list_organizations" => await ListOrganizationsAsync(ct),
                "list_signatures" => await ListSignaturesAsync(Text(args, "organization"), ct),
                "get_signature" => await GetSignatureAsync(Text(args, "slug"), ct),
                "list_rules" => await ListRulesAsync(ct),
                "list_campaigns" => await ListCampaignsAsync(ct),
                "search_users" => SearchUsers(Text(args, "query"), Number(args, "limit", 10, 1, 25)),
                "preview_signature" => await PreviewAsync(Text(args, "upn"), Text(args, "kind"), Text(args, "template"), ct),
                "get_audit_log" => await AuditAsync(Number(args, "limit", 25, 1, 100), Text(args, "action"), ct),
                _ => LicenseDto.From(await license.GetStatusAsync(ct)),
            };
            return ToolResult(JsonSerializer.Serialize(data, Json), isError: false);
        }
        catch (ToolInputException ex)
        {
            // Napaka v vhodu je rezultat orodja (model jo vidi in popravi), ne napaka protokola.
            return ToolResult(ex.Message, isError: true);
        }
    }

    private static JsonObject ToolResult(string text, bool isError) => new()
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
        ["isError"] = isError,
    };

    private static string? Text(JsonObject args, string key) =>
        args[key] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;

    private static int Number(JsonObject args, string key, int fallback, int min, int max)
    {
        if (args[key] is not JsonValue v)
        {
            return fallback;
        }

        if (v.TryGetValue<int>(out var i))
        {
            return Math.Clamp(i, min, max);
        }

        if (v.TryGetValue<double>(out var d))
        {
            return Math.Clamp((int)d, min, max);
        }

        throw new ToolInputException($"'{key}' must be a number.");
    }

    private async Task<object> ListOrganizationsAsync(CancellationToken ct)
    {
        var organizations = await db.Organizations.AsNoTracking().OrderBy(o => o.Name).ToListAsync(ct);
        var slugs = organizations.ToDictionary(o => o.Id, o => o.Slug);
        return organizations.Select(o => new
        {
            o.Slug,
            o.Name,
            parent = o.ParentId is { } p ? slugs.GetValueOrDefault(p) : null,
            fields = o.GetFields(),
        });
    }

    private async Task<object> ListSignaturesAsync(string? organization, CancellationToken ct)
    {
        var organizations = await db.Organizations.AsNoTracking().ToDictionaryAsync(o => o.Id, o => o.Slug, ct);
        var templates = await db.Templates.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct);
        if (organization is not null)
        {
            var id = organizations.FirstOrDefault(o => string.Equals(o.Value, organization, StringComparison.OrdinalIgnoreCase)).Key;
            if (id == Guid.Empty)
            {
                throw new ToolInputException($"Organization '{organization}' does not exist (see list_organizations).");
            }

            templates = [.. templates.Where(t => t.OrganizationId == id)];
        }

        return templates.Select(t => new
        {
            t.Slug,
            t.Name,
            t.Description,
            organization = organizations.GetValueOrDefault(t.OrganizationId),
            status = t.Status,
            t.PublishedVersion,
            t.HasUnpublishedChanges,
            t.ReviewRequested,
            updatedUtc = RuleSchedule.AsUtc(t.UpdatedUtc),
            t.UpdatedBy,
        });
    }

    private async Task<object> GetSignatureAsync(string? slug, CancellationToken ct)
    {
        if (slug is null)
        {
            throw new ToolInputException("'slug' is required.");
        }

        var template = await db.Templates.AsNoTracking().FirstOrDefaultAsync(t => t.Slug == slug, ct)
                       ?? throw new ToolInputException($"Signature '{slug}' does not exist (see list_signatures).");
        var published = template.PublishedVersion is { } version
            ? await db.TemplateVersions.AsNoTracking().FirstOrDefaultAsync(v => v.TemplateId == template.Id && v.Version == version, ct)
            : null;
        return new
        {
            template.Slug,
            template.Name,
            status = template.Status,
            template.PublishedVersion,
            template.HasUnpublishedChanges,
            draft = new { template.NewHtml, template.NewText, template.ReplyHtml, template.ReplyText },
            published = published is null ? null : new { published.NewHtml, published.NewText, published.ReplyHtml, published.ReplyText, published.Comment },
        };
    }

    private async Task<object> ListRulesAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var organizations = await db.Organizations.AsNoTracking().ToDictionaryAsync(o => o.Id, o => o.Slug, ct);
        var templates = await db.Templates.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Slug, ct);
        var rules = await db.Rules.AsNoTracking().OrderBy(r => r.Priority).ThenBy(r => r.CreatedUtc).ToListAsync(ct);
        return rules.Select((r, index) => new
        {
            order = index + 1,
            r.Priority,
            state = RuleSchedule.StateOf(r, now),
            signature = templates.GetValueOrDefault(r.TemplateId),
            organization = organizations.GetValueOrDefault(r.OrganizationId),
            r.Description,
            criteria = new
            {
                r.Department,
                r.CompanyName,
                r.UpnSuffix,
                people = Audience.ReadPeople(r.PeopleJson),
                groups = Audience.ReadGroups(r.GroupsJson).Select(g => g.Name),
            },
            startsUtc = RuleSchedule.AsUtc(r.StartsUtc),
            endsUtc = RuleSchedule.AsUtc(r.EndsUtc),
        });
    }

    private async Task<object> ListCampaignsAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var organizations = await db.Organizations.AsNoTracking().ToDictionaryAsync(o => o.Id, o => o.Slug, ct);
        var totals = await db.CampaignStats.AsNoTracking()
            .GroupBy(s => s.CampaignId)
            .Select(g => new { Id = g.Key, Served = g.Sum(x => x.Served), Clicks = g.Sum(x => x.Clicks) })
            .ToDictionaryAsync(x => x.Id, ct);
        var campaigns = await db.Campaigns.AsNoTracking().OrderBy(c => c.Priority).ThenBy(c => c.CreatedUtc).ToListAsync(ct);
        return campaigns.Select(c =>
        {
            var start = RuleSchedule.ToOffset(c.StartsUtc);
            var end = RuleSchedule.ToOffset(c.EndsUtc);
            var state = !c.Enabled ? "Disabled"
                : c.ApprovedBy is null ? "PendingApproval"
                : end is { } e && e <= now ? "Ended"
                : start is { } s && s > now ? "Scheduled"
                : "Active";
            var total = totals.GetValueOrDefault(c.Id);
            return new
            {
                c.Name,
                state,
                organization = organizations.GetValueOrDefault(c.OrganizationId),
                c.TargetUrl,
                c.Priority,
                c.IncludeInReplies,
                startsUtc = RuleSchedule.AsUtc(c.StartsUtc),
                endsUtc = RuleSchedule.AsUtc(c.EndsUtc),
                approvedBy = c.ApprovedBy,
                served = total?.Served ?? 0,
                clicks = total?.Clicks ?? 0,
            };
        });
    }

    private object SearchUsers(string? query, int limit)
    {
        if (query is null)
        {
            throw new ToolInputException("'query' is required.");
        }

        bool Hit(string? value) => value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true;
        var found = directory.All
            .Where(u => Hit(u.DisplayName) || Hit(u.UserPrincipalName) || Hit(u.Mail) || Hit(u.Department) || Hit(u.JobTitle))
            .OrderBy(u => u.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new
        {
            total = found.Count,
            users = found.Take(limit).Select(u => new { u.UserPrincipalName, u.DisplayName, u.JobTitle, u.Department, u.CompanyName, u.Mail }),
        };
    }

    private async Task<object> PreviewAsync(string? upn, string? kind, string? template, CancellationToken ct)
    {
        if (upn is null)
        {
            throw new ToolInputException("'upn' is required.");
        }

        var user = directory.FindByUpn(upn) ?? throw new ToolInputException($"User '{upn}' is not in the directory (see search_users).");
        var signatureKind = kind?.ToLowerInvariant() switch
        {
            null or "new" => SignatureKind.New,
            "reply" => SignatureKind.Reply,
            _ => throw new ToolInputException("'kind' must be 'new' or 'reply'."),
        };

        try
        {
            var rendered = await signatures.RenderAsync(user, signatureKind, template, cancellationToken: ct);
            return new { user = user.UserPrincipalName, signature = rendered.TemplateId, kind = signatureKind.ToString().ToLowerInvariant(), rendered.Html, rendered.Text };
        }
        catch (NoSignatureAssignedException)
        {
            throw new ToolInputException($"No rule assigns a signature to {user.UserPrincipalName} (see list_rules).");
        }
        catch (KeyNotFoundException ex)
        {
            throw new ToolInputException(ex.Message);
        }
    }

    private async Task<object> AuditAsync(int limit, string? action, CancellationToken ct)
    {
        var query = db.Audit.AsNoTracking();
        if (action is not null)
        {
            var prefix = action.ToLowerInvariant();
            query = query.Where(a => a.Action.ToLower().StartsWith(prefix));
        }

        var entries = await query.OrderByDescending(a => a.TimestampUtc).Take(limit).ToListAsync(ct);
        return entries.Select(a => new { timestampUtc = RuleSchedule.AsUtc(a.TimestampUtc), a.Actor, a.Action, a.EntityType, a.Summary });
    }

    private sealed class ToolInputException(string message) : Exception(message);

    private sealed class McpException(int code, string message) : Exception(message)
    {
        public int Code { get; } = code;
    }
}
