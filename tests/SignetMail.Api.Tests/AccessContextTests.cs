using SignetMail.Api.Data;
using SignetMail.Api.Portal;

namespace SignetMail.Api.Tests;

public sealed class AccessContextTests
{
    private static readonly Organization Group = new() { Slug = "group", Name = "Group" };
    private static readonly Organization Acme = new() { Slug = "acme", Name = "Acme", ParentId = Group.Id };
    private static readonly Organization Tes = new() { Slug = "tex", Name = "Tex", ParentId = Group.Id };
    private static readonly Organization AcmeUnit = new() { Slug = "acme-hc", Name = "Acme HC", ParentId = Acme.Id };
    private static readonly Organization[] Organizations = [Group, Acme, Tes, AcmeUnit];

    private static readonly Guid AcmeTemplate = Guid.NewGuid();
    private static readonly Guid TesTemplate = Guid.NewGuid();
    private static readonly Dictionary<Guid, Guid> TemplateOrganization = new() { [AcmeTemplate] = Acme.Id, [TesTemplate] = Tes.Id };

    private static readonly PortalUser Ana = new("ana@skupina-primer.si", null, "Ana");

    private static AccessContext For(params RoleAssignment[] assignments) =>
        AccessContext.Create(Ana, assignments, Organizations, TemplateOrganization);

    private static RoleAssignment Role(PortalRole role, ScopeType scope, Guid? id = null, string principal = "ana@skupina-primer.si") =>
        new() { Principal = principal, Role = role, ScopeType = scope, ScopeId = id };

    [Fact]
    public void Organization_role_applies_to_all_descendants_but_not_siblings_or_parent()
    {
        var access = For(Role(PortalRole.Admin, ScopeType.Organization, Acme.Id));

        Assert.Equal(PortalRole.Admin, access.RoleForOrganization(Acme.Id));
        Assert.Equal(PortalRole.Admin, access.RoleForOrganization(AcmeUnit.Id));
        Assert.Equal(PortalRole.None, access.RoleForOrganization(Tes.Id));
        Assert.Equal(PortalRole.None, access.RoleForOrganization(Group.Id));
        Assert.Equal(PortalRole.Admin, access.RoleForTemplate(AcmeTemplate));
        Assert.Equal(PortalRole.None, access.RoleForTemplate(TesTemplate));
    }

    [Fact]
    public void Highest_role_wins()
    {
        var access = For(
            Role(PortalRole.Viewer, ScopeType.Organization, Group.Id),
            Role(PortalRole.Editor, ScopeType.Template, AcmeTemplate));

        Assert.Equal(PortalRole.Viewer, access.RoleForOrganization(Acme.Id));
        Assert.Equal(PortalRole.Editor, access.RoleForTemplate(AcmeTemplate));
        Assert.Equal(PortalRole.Viewer, access.RoleForTemplate(TesTemplate));
    }

    [Fact]
    public void Template_role_makes_its_organization_and_ancestors_visible_but_grants_nothing_on_them()
    {
        var access = For(Role(PortalRole.Editor, ScopeType.Template, TesTemplate));

        Assert.Equal(new[] { Group.Id, Tes.Id }.Order(), access.VisibleOrganizations().Order());
        Assert.Equal(PortalRole.None, access.RoleForOrganization(Tes.Id));
        Assert.Equal(PortalRole.Editor, access.RoleForTemplate(TesTemplate));
    }

    [Fact]
    public void Global_owner_has_owner_everywhere()
    {
        var access = For(Role(PortalRole.Owner, ScopeType.Global));

        Assert.True(access.IsOwner);
        Assert.Equal(PortalRole.Owner, access.RoleForOrganization(AcmeUnit.Id));
        Assert.Equal(PortalRole.Owner, access.RoleForTemplate(TesTemplate));
        Assert.Equal(4, access.VisibleOrganizations().Count);
    }

    [Fact]
    public void Assignments_of_other_people_are_ignored_and_object_id_matches()
    {
        var byObjectId = new PortalUser("ana@skupina-primer.si", "11111111-2222-3333-4444-555555555555", "Ana");
        var access = AccessContext.Create(byObjectId,
            [
                Role(PortalRole.Owner, ScopeType.Global, principal: "marko@skupina-primer.si"),
                Role(PortalRole.Editor, ScopeType.Organization, Tes.Id, principal: "11111111-2222-3333-4444-555555555555"),
            ],
            Organizations, TemplateOrganization);

        Assert.False(access.IsOwner);
        Assert.Equal(PortalRole.Editor, access.RoleForOrganization(Tes.Id));
    }

    [Fact]
    public void Effective_fields_inherit_from_ancestors_and_blank_values_do_not_erase()
    {
        var group = new Organization { Slug = "g", Name = "G" };
        group.SetFields(new Dictionary<string, string> { ["name"] = "Skupina", ["address"] = "Ljubljana", ["logoUrl"] = "g.png" });
        var child = new Organization { Slug = "c", Name = "C", ParentId = group.Id };
        child.SetFields(new Dictionary<string, string> { ["name"] = "Hči", ["logoUrl"] = "" });

        var fields = new OrganizationTree([group, child]).EffectiveFields(child.Id);

        Assert.Equal("Hči", fields["name"]);
        Assert.Equal("Ljubljana", fields["address"]);
        Assert.Equal("g.png", fields["logoUrl"]);
    }
}
