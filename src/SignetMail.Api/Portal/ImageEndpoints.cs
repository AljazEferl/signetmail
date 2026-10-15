using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api.Data;

namespace SignetMail.Api.Portal;

public sealed record ImageDto(Guid Id, string Url, string FileName, string? OriginalName, string Kind, long Size, DateTime UploadedUtc, string UploadedBy);

/// <summary>Knjižnica slik: logotipi, pasice kampanj in druge slike za podpise, z javnim naslovom /uploads/….</summary>
public static partial class PortalEndpoints
{
    private static readonly HashSet<string> ImageKinds = ["image", "banner", "logo"];

    private static void MapImages(RouteGroupBuilder portal)
    {
        portal.MapGet("/images", ListImages);
        portal.MapPost("/images", UploadImage);
        portal.MapDelete("/images/{id:guid}", DeleteImage);
    }

    private static bool CanEditSomewhere(AccessContext access) =>
        access.IsOwner || access.Tree.All.Any(o => access.RoleForOrganization(o.Id) >= PortalRole.Editor);

    internal static async Task RememberImageAsync(SignetMailDbContext db, string fileName, string? originalName, string kind, long size, string actor, CancellationToken ct)
    {
        if (await db.Images.AnyAsync(i => i.FileName == fileName, ct)) return;
        db.Images.Add(new UploadedImage
        {
            FileName = fileName,
            OriginalName = originalName is { Length: > 0 } n ? n[..Math.Min(n.Length, 200)] : null,
            Kind = kind,
            Size = size,
            UploadedUtc = DateTime.UtcNow,
            UploadedBy = actor,
        });
    }

    private static async Task<IResult> ListImages(HttpContext http, SignetMailDbContext db, IOptions<SignetMailOptions> options, CancellationToken ct)
    {
        var access = Access(http);
        if (!access.HasAnyRole) return Forbidden();
        var baseUrl = Addin.AddinEndpoints.PublicBaseUrl(http, options.Value);
        var images = await db.Images.AsNoTracking().OrderByDescending(i => i.UploadedUtc).Take(500).ToListAsync(ct);
        return Results.Ok(images.Select(i => new ImageDto(i.Id, $"{baseUrl}{LogoUploads.RoutePrefix}{i.FileName}", i.FileName, i.OriginalName, i.Kind, i.Size, i.UploadedUtc, i.UploadedBy)));
    }

    /// <summary>Telo je sama slika (kot pri logotipu); ?kind=banner|image in ?name=izvirno ime datoteke.</summary>
    private static async Task<IResult> UploadImage(string? kind, string? name, HttpContext http, SignetMailDbContext db, IOptions<SignetMailOptions> options, IHostEnvironment environment, CancellationToken ct)
    {
        var access = Access(http);
        if (!CanEditSomewhere(access)) return Forbidden("Slike nalaga Editor ali Admin.");
        var imageKind = kind is not null && ImageKinds.Contains(kind) ? kind : "image";

        var (data, extension, error, status) = await LogoUploads.ReadImageAsync(http.Request, ct);
        if (error is not null) return Problem(status, error);

        var fileName = await LogoUploads.SaveAsync(LogoUploads.Directory(options, environment), data, extension, ct);
        await RememberImageAsync(db, fileName, name, imageKind, data.Length, Actor(access), ct);
        db.AddAudit(Actor(access), "image.upload", "Image", null, null, $"Uploaded {imageKind} {name} ({fileName})");
        await db.SaveChangesAsync(ct);

        var image = await db.Images.AsNoTracking().FirstAsync(i => i.FileName == fileName, ct);
        var baseUrl = Addin.AddinEndpoints.PublicBaseUrl(http, options.Value);
        return Results.Ok(new ImageDto(image.Id, $"{baseUrl}{LogoUploads.RoutePrefix}{fileName}", fileName, image.OriginalName, image.Kind, image.Size, image.UploadedUtc, image.UploadedBy));
    }

    /// <summary>Odstrani sliko iz knjižnice. Datoteka ostane dosegljiva: v že poslanih sporočilih bi sicer manjkala.</summary>
    private static async Task<IResult> DeleteImage(Guid id, HttpContext http, SignetMailDbContext db, CancellationToken ct)
    {
        var access = Access(http);
        if (!CanEditSomewhere(access)) return Forbidden("Slike ureja Editor ali Admin.");
        var image = await db.Images.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (image is null) return Problem(404, "Slika ne obstaja.");
        db.Images.Remove(image);
        db.AddAudit(Actor(access), "image.delete", "Image", null, null, $"Removed {image.OriginalName ?? image.FileName} from the library");
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
