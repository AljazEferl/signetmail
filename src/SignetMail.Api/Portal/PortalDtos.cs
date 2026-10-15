using SignetMail.Api.Data;
using SignetMail.Core.Models;

namespace SignetMail.Api.Portal;

public sealed record MeDto(string Upn, string DisplayName, PortalRole GlobalRole, bool IsOwner, bool HasAnyAccess, bool GroupsOverage = false, bool ConsentRequired = false, bool IsPlatformAdmin = false);

public sealed record OrganizationDto(
    Guid Id,
    string Slug,
    string Name,
    Guid? ParentId,
    Dictionary<string, string> Fields,
    Dictionary<string, string> EffectiveFields,
    PortalRole Role,
    int TemplateCount,
    DateTime UpdatedUtc);

public sealed record OrganizationInput(string Name, string? Slug = null, Guid? ParentId = null, Dictionary<string, string>? Fields = null);

public sealed record TemplateSummaryDto(
    Guid Id,
    Guid OrganizationId,
    string Slug,
    string Name,
    string? Description,
    TemplateStatus Status,
    int? PublishedVersion,
    bool HasUnpublishedChanges,
    bool ReviewRequested,
    string? ReviewRequestedBy,
    DateTime UpdatedUtc,
    string UpdatedBy,
    PortalRole Role);

public sealed record TemplateDto(
    TemplateSummaryDto Summary,
    string NewHtml,
    string NewText,
    string? ReplyHtml,
    string? ReplyText);

public sealed record TemplateCreateInput(string Slug, string Name, string? Description = null, Guid? CopyFromTemplateId = null);

public sealed record TemplateUpdateInput(string Name, string? Description, string NewHtml, string NewText, string? ReplyHtml, string? ReplyText);

public sealed record ImportInput(Guid OrganizationId, string Html, string? SampleUpn = null);

public sealed record ImportNoteDto(string Code, string? Detail);

public sealed record ImportReplacementDto(string Variable, string Source, int Count);

/// <summary>Rezultat uvoza: predloga (Liquid), predogled za vzorčno osebo ter poročilo, kaj je bilo pretvorjeno.</summary>
public sealed record ImportDto(
    string Html,
    string Text,
    string PreviewHtml,
    string PreviewText,
    string SampleUpn,
    string SampleDisplayName,
    IReadOnlyList<ImportReplacementDto> Replacements,
    IReadOnlyList<ImportNoteDto> Notes);

public sealed record PublishInput(string? Comment = null);

public sealed record VersionDto(int Version, string? Comment, DateTime PublishedUtc, string PublishedBy, bool IsLive);

/// <param name="Content">Neshranjena vsebina iz urejevalnika; če je podana, ima prednost pred Source/Version.</param>
public sealed record PreviewInput(
    string? Upn = null,
    SignatureKind Kind = SignatureKind.New,
    string Source = "draft",
    int? Version = null,
    Guid? OrganizationId = null,
    PreviewContent? Content = null,
    bool HideOptional = false);

public sealed record PreviewContent(string NewHtml, string NewText, string? ReplyHtml = null, string? ReplyText = null);

public sealed record PreviewDto(string Html, string Text, string Hash, string UserUpn, string UserDisplayName, string OrganizationName);

public sealed record RuleDto(
    Guid Id,
    Guid OrganizationId,
    string OrganizationName,
    Guid TemplateId,
    string TemplateName,
    int Priority,
    bool Enabled,
    string? Description,
    string? Department,
    string? CompanyName,
    string? UpnSuffix,
    bool CanEdit,
    DateTime? StartsUtc = null,
    DateTime? EndsUtc = null,
    string State = "Active",
    IReadOnlyList<string>? People = null,
    IReadOnlyList<AudienceGroup>? Groups = null);

public sealed record RuleInput(
    Guid TemplateId,
    int? Priority = null,
    bool Enabled = true,
    string? Description = null,
    string? Department = null,
    string? CompanyName = null,
    string? UpnSuffix = null,
    DateTime? StartsUtc = null,
    DateTime? EndsUtc = null,
    IReadOnlyList<string>? People = null,
    IReadOnlyList<AudienceGroup>? Groups = null);

public sealed record AccessDto(Guid Id, string Principal, string? DisplayName, PortalRole Role, ScopeType ScopeType, Guid? ScopeId, DateTime CreatedUtc, string CreatedBy);

public sealed record AccessInput(string Principal, PortalRole Role, ScopeType ScopeType, Guid? ScopeId = null, string? DisplayName = null);

public sealed record DirectoryGroupDto(string Id, string Name);

public sealed record GroupListDto(IReadOnlyList<DirectoryGroupDto> Groups, string? Error);

public sealed record DirectoryUserDto(string Upn, string DisplayName, string? JobTitle, string? Department, string? CompanyName);

public sealed record ResolveDto(
    string Upn,
    string DisplayName,
    string? TemplateSlug,
    string? TemplateName,
    string? OrganizationSlug,
    string? OrganizationName,
    string? Html,
    string? Message,
    string? RuleName = null,
    int? RulePriority = null,
    string? CampaignName = null,
    string? ReplyHtml = null);

public sealed record AuditDto(Guid Id, DateTime TimestampUtc, string Actor, string Action, string EntityType, Guid? EntityId, Guid? OrganizationId, string Summary);
