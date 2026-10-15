using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SignetMail.Api.Signatures;
using SignetMail.Api.Users;

namespace SignetMail.Api.Tests;

/// <summary>Knjižnica slik in javne vizitke (.vcf).</summary>
public sealed class ImageLibraryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Owner = "ana.novak@primer.si";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private sealed record Image(Guid Id, string Url, string? OriginalName, string Kind);

    [Fact]
    public async Task Uploaded_images_are_listed_and_removal_keeps_the_address_working()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var content = new ByteArrayContent(Png);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        var response = await owner.PostAsync("/api/portal/images?kind=banner&name=jesen.png", content);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        var image = JsonSerializer.Deserialize<Image>(body, Json)!;
        Assert.Equal("banner", image.Kind);
        Assert.Equal("jesen.png", image.OriginalName);

        var list = JsonSerializer.Deserialize<List<Image>>(await owner.GetStringAsync("/api/portal/images"), Json)!;
        Assert.Contains(list, i => i.Id == image.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/portal/images/{image.Id}")).StatusCode);
        list = JsonSerializer.Deserialize<List<Image>>(await owner.GetStringAsync("/api/portal/images"), Json)!;
        Assert.DoesNotContain(list, i => i.Id == image.Id);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync(new Uri(image.Url).AbsolutePath)).StatusCode);
    }

    [Fact]
    public async Task Text_is_not_accepted_as_an_image()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var content = new ByteArrayContent("<svg/>"u8.ToArray());
        content.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await owner.PostAsync("/api/portal/images", content)).StatusCode);
    }

    [Fact]
    public async Task Vcard_link_works_without_sign_in_and_cannot_be_forged()
    {
        await factory.CreateUserClientAsync(Owner);
        var user = factory.Services.GetRequiredService<UserDirectory>().FindByUpn(Owner)!;
        var url = new Uri(await factory.Services.GetRequiredService<VcardLinks>().UrlAsync("http://localhost", user, CancellationToken.None));

        var anonymous = factory.CreateClient();
        var response = await anonymous.GetAsync(url.AbsolutePath);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/vcard", response.Content.Headers.ContentType?.MediaType);
        var card = await response.Content.ReadAsStringAsync();
        Assert.Contains("FN:Ana Novak", card);
        Assert.Contains("EMAIL;TYPE=INTERNET,WORK:ana.novak@primer.si", card);

        var forged = url.AbsolutePath.Replace("ana.novak", "marko.kranjc", StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(forged)).StatusCode);
    }
}
