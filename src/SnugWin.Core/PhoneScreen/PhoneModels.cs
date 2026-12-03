using System.Text.Json;
using System.Text.Json.Serialization;

namespace SnugWin.Core.PhoneScreen;

/// <summary>
/// 竖握时的手机屏幕尺寸（短边在前）。自定义比例也适用（如 9x20 与 1080x2400 等价）。
/// </summary>
public sealed record PhoneScreenSpec(
    [property: JsonPropertyName("width")] int Width,
    [property: JsonPropertyName("height")] int Height,
    [property: JsonPropertyName("points")] int? Points = null)
{
    public bool IsValid => Width > 0 && Height > 0 && Width <= Height && (Points ?? 1) > 0;

    public static PhoneScreenSpec? Custom(int? a, int? b)
    {
        if (a is null || b is null) return null;
        if (a <= 0 || a > 20000 || b <= 0 || b > 20000) return null;
        return new PhoneScreenSpec(Math.Min(a.Value, b.Value), Math.Max(a.Value, b.Value));
    }
}

public sealed record PhoneModel(string Brand, string Name, PhoneScreenSpec Screen)
{
    public string Id => $"{Brand} {Name}";
}

public sealed record PhoneChoice(
    [property: JsonPropertyName("model")] string? Model,
    [property: JsonPropertyName("screen")] PhoneScreenSpec Screen)
{
    public static readonly PhoneChoice Standard = new(
        "Apple iPhone 17 Pro Max",
        new PhoneScreenSpec(1320, 2868, 440));

    public static PhoneChoice FromModel(PhoneModel model) => new(model.Id, model.Screen);
}

public sealed record PhoneBrand(
    string Name,
    IReadOnlyList<string> Aliases,
    IReadOnlyList<PhoneModel> Models);

public sealed class PhoneCatalogException(string message) : Exception(message);

public sealed class PhoneCatalog
{
    public static readonly PhoneCatalog Empty = new([]);

    public IReadOnlyList<PhoneBrand> Brands { get; }
    public IReadOnlyList<PhoneModel> Models { get; }

    private PhoneCatalog(IReadOnlyList<PhoneBrand> brands)
    {
        Brands = brands;
        Models = brands.SelectMany(b => b.Models).ToList();
    }

    public static PhoneCatalog LoadFromFile(string path)
    {
        var json = File.ReadAllText(path);
        return Parse(json);
    }

    public static PhoneCatalog Parse(string json)
    {
        CatalogFile? file;
        try
        {
            file = JsonSerializer.Deserialize<CatalogFile>(json);
        }
        catch (Exception ex)
        {
            throw new PhoneCatalogException($"无法解析机型库 JSON：{ex.Message}");
        }

        if (file?.Brands is null)
            throw new PhoneCatalogException("机型库缺少 brands 字段");

        var seenBrands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenModels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var brands = new List<PhoneBrand>(file.Brands.Count);

        foreach (var b in file.Brands)
        {
            if (string.IsNullOrWhiteSpace(b.Name) || b.Models is null || b.Models.Count == 0)
                throw new PhoneCatalogException($"品牌「{b.Name}」名称为空或没有机型");

            if (!seenBrands.Add(b.Name.Trim()))
                throw new PhoneCatalogException($"品牌「{b.Name}」重复");

            var models = new List<PhoneModel>(b.Models.Count);
            foreach (var entry in b.Models)
            {
                if (entry.Screen is null || entry.Screen.Count != 2)
                    throw new PhoneCatalogException($"{b.Name} {entry.Name}：screen 必须为 [宽, 高]");

                var spec = new PhoneScreenSpec(entry.Screen[0], entry.Screen[1], entry.Points);
                var model = new PhoneModel(b.Name, entry.Name, spec);
                if (string.IsNullOrWhiteSpace(entry.Name) || !spec.IsValid)
                    throw new PhoneCatalogException($"{model.Id}：分辨率必须为正数且竖握（宽 <= 高）");

                if (!seenModels.Add(model.Id.Trim()))
                    throw new PhoneCatalogException($"{model.Id}：型号重复");

                models.Add(model);
            }

            brands.Add(new PhoneBrand(b.Name, b.Aliases ?? [], models));
        }

        return new PhoneCatalog(brands);
    }

    public PhoneModel? FindModel(string id) =>
        Models.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.Ordinal));

    public PhoneChoice Resolve(PhoneChoice choice)
    {
        if (choice.Model is null) return choice;
        var found = FindModel(choice.Model);
        return found is null ? choice : PhoneChoice.FromModel(found);
    }

    private sealed class CatalogFile
    {
        [JsonPropertyName("brands")]
        public List<BrandEntry>? Brands { get; set; }
    }

    private sealed class BrandEntry
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("aliases")]
        public List<string>? Aliases { get; set; }

        [JsonPropertyName("models")]
        public List<ModelEntry>? Models { get; set; }
    }

    private sealed class ModelEntry
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("screen")]
        public List<int>? Screen { get; set; }

        [JsonPropertyName("points")]
        public int? Points { get; set; }
    }
}
