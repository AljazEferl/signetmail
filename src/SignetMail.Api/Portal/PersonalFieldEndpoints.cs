using SignetMail.Api.Data;
using SignetMail.Api.Signatures;
using SignetMail.Api.Tenancy;

namespace SignetMail.Api.Portal;

public static partial class PortalEndpoints
{
    private static void MapPersonalFields(RouteGroupBuilder portal)
    {
        portal.MapGet("/personal-fields", async (HttpContext http, SignetMailDbContext db, TenantContext tenants, CancellationToken ct) =>
            Access(http).HasAnyRole ? Results.Ok(await PersonalFields.ReadDefinitionsAsync(db, tenants.CurrentId, ct)) : Forbidden());

        portal.MapPut("/personal-fields", async (List<PersonalFieldDefinition> definitions, HttpContext http, SignetMailDbContext db, PersonalFields fields, CancellationToken ct) =>
        {
            var access = Access(http);
            if (!access.IsOwner) return Forbidden("Polja, ki jih uredijo uporabniki, določi lastnik.");
            var error = await fields.SaveDefinitionsAsync(db, definitions, ct);
            if (error is not null) return Problem(400, error);
            db.AddAudit(Actor(access), "fields.personal", "Settings", null, null, $"Personal fields: {string.Join(", ", definitions.Select(d => d.Key))}");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }
}
