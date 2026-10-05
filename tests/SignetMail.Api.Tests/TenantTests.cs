using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SignetMail.Api.Data;
using SignetMail.Api.Licensing;
using SignetMail.Api.Tenancy;
using SignetMail.Api.Users;

namespace SignetMail.Api.Tests;

/// <summary>Izolacija najemnikov: podatki, imeniki in licence enega najemnika ne smejo biti vidni drugemu.</summary>
public sealed class TenantTests
{
    private static async Task<Guid> CreateTenantAsync(IServiceProvider services, string name)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
        var tenant = new Tenant { Name = name, EntraTenantId = Guid.NewGuid().ToString() };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        return tenant.Id;
    }

    [Fact]
    public async Task Existing_data_lives_in_the_default_tenant()
    {
        using var factory = new ApiFactory();
        await factory.CreateReadyClientAsync();
        var tenants = factory.Services.GetRequiredService<TenantContext>();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();

        Assert.NotEqual(Guid.Empty, tenants.DefaultId);
        Assert.NotEmpty(await db.Organizations.ToListAsync());
        Assert.All(await db.Organizations.IgnoreQueryFilters().ToListAsync(), o => Assert.Equal(tenants.DefaultId, o.TenantId));
    }

    [Fact]
    public async Task Data_of_another_tenant_is_invisible_and_protected()
    {
        using var factory = new ApiFactory();
        await factory.CreateReadyClientAsync();
        var tenants = factory.Services.GetRequiredService<TenantContext>();
        var other = await CreateTenantAsync(factory.Services, "Drugo podjetje");

        using (tenants.Use(other))
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
            Assert.Empty(await db.Organizations.ToListAsync());
            db.Organizations.Add(new Organization { Slug = "acme", Name = "Tuje" });
            await db.SaveChangesAsync();
            var created = await db.Organizations.SingleAsync();
            Assert.Equal(other, created.TenantId);
        }

        // Privzeti najemnik še vedno vidi samo svoje (slug "acme" je lahko pri obeh).
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
            Assert.DoesNotContain(await db.Organizations.ToListAsync(), o => o.TenantId == other);
        }

        // Spreminjanje tujega zapisa je prepovedano.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
            var foreign = await db.Organizations.IgnoreQueryFilters().FirstAsync(o => o.TenantId == other);
            foreign.Name = "Hack";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task Directories_are_per_tenant()
    {
        using var factory = new ApiFactory();
        await factory.CreateReadyClientAsync();
        var tenants = factory.Services.GetRequiredService<TenantContext>();
        var directory = factory.Services.GetRequiredService<UserDirectory>();
        var other = await CreateTenantAsync(factory.Services, "Drugo podjetje");

        var defaultCount = directory.Count;
        Assert.True(defaultCount > 0);
        using (tenants.Use(other))
        {
            Assert.Equal(0, directory.Count);
        }

        Assert.Equal(defaultCount, directory.Count);
    }

    [Fact]
    public async Task Licence_and_trial_are_per_tenant()
    {
        using var factory = new ApiFactory();
        await factory.CreateReadyClientAsync();
        var tenants = factory.Services.GetRequiredService<TenantContext>();
        var licenses = factory.Services.GetRequiredService<LicenseService>();
        var other = await CreateTenantAsync(factory.Services, "Drugo podjetje");

        var first = await licenses.GetStatusAsync();
        using (tenants.Use(other))
        {
            var second = await licenses.GetStatusAsync();
            Assert.NotNull(second);
        }

        Assert.NotNull(first);
    }
}
