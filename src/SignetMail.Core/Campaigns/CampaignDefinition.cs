using SignetMail.Core.Assignment;
using SignetMail.Core.Models;

namespace SignetMail.Core.Campaigns;

/// <summary>Kampanja za izbiro ob izrisu podpisa: pasica, občinstvo (enaki kriteriji kot pri pravilih) in časovno okno.</summary>
public sealed record CampaignDefinition
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string BannerUrl { get; init; }
    public required string TargetUrl { get; init; }
    public required string AltText { get; init; }
    public required string UtmCampaign { get; init; }
    public bool IncludeInReplies { get; init; }

    /// <summary>Občinstvo in okno veljavnosti (TemplateId se ne uporablja).</summary>
    public TemplateRule Audience { get; init; } = new();
}

public static class CampaignSelector
{
    /// <summary>
    /// Prva kampanja (po vrstnem redu seznama = prioriteta), ki ob <paramref name="now"/> velja in ustreza uporabniku.
    /// Uporabnik dobi največ eno pasico.
    /// </summary>
    public static CampaignDefinition? Select(UserProfile user, IEnumerable<CampaignDefinition> campaigns, SignatureKind kind, DateTimeOffset now)
    {
        foreach (var campaign in campaigns)
        {
            if (kind == SignatureKind.Reply && !campaign.IncludeInReplies)
            {
                continue;
            }

            if (campaign.Audience.IsActiveAt(now) && TemplateAssignment.Matches(user, campaign.Audience))
            {
                return campaign;
            }
        }

        return null;
    }
}
