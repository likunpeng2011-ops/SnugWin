using SnugWin.Core.PhoneScreen;
using Xunit;

namespace SnugWin.Core.Tests.PhoneScreen;

public sealed class PhoneModelsTests
{
    [Fact]
    public void BundledPhoneModelsJson_LoadsAndValidatesCleanly()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "assets", "phone-models.json");
        Assert.True(File.Exists(path), $"Missing {path}");

        var catalog = PhoneCatalog.LoadFromFile(path);
        Assert.True(catalog.Brands.Count >= 10);
        Assert.True(catalog.Models.Count >= 100);

        var standard = catalog.FindModel(PhoneChoice.Standard.Model!);
        Assert.NotNull(standard);
        Assert.Equal(PhoneChoice.Standard.Screen, standard.Screen);
    }

    [Fact]
    public void CustomPhoneScreen_NormalizesLandscapeToPortrait_AndRejectsInvalid()
    {
        var custom = PhoneScreenSpec.Custom(2400, 1080);
        Assert.NotNull(custom);
        Assert.Equal(1080, custom.Width);
        Assert.Equal(2400, custom.Height);
        Assert.True(custom.IsValid);

        Assert.Null(PhoneScreenSpec.Custom(0, 1080));
        Assert.Null(PhoneScreenSpec.Custom(-10, 1080));
        Assert.Null(PhoneScreenSpec.Custom(20001, 1080));
        Assert.Null(PhoneScreenSpec.Custom(null, 1080));
    }

    [Fact]
    public void Resolve_UpdatesKnownModel_AndKeepsCustomOrRemovedModel()
    {
        const string json = """
            {
              "brands": [
                {
                  "name": "TestBrand",
                  "aliases": ["tb"],
                  "models": [
                    { "name": "Phone A", "screen": [1200, 2600] }
                  ]
                }
              ]
            }
            """;
        var catalog = PhoneCatalog.Parse(json);

        var stale = new PhoneChoice("TestBrand Phone A", new PhoneScreenSpec(1000, 2000));
        var resolved = catalog.Resolve(stale);
        Assert.Equal(1200, resolved.Screen.Width);
        Assert.Equal(2600, resolved.Screen.Height);

        var custom = new PhoneChoice(null, new PhoneScreenSpec(9, 20));
        Assert.Equal(custom, catalog.Resolve(custom));

        var removed = new PhoneChoice("Removed Model", new PhoneScreenSpec(1080, 2400));
        Assert.Equal(removed, catalog.Resolve(removed));
    }
}
