using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Shoko.Models.Enums;

namespace Shoko.Server.Services;

/// <summary>
/// Reads and writes the per-field choice of metadata source stored on a series
/// or an episode.
/// </summary>
/// <remarks>
/// The choice is a small JSON object keyed by field name, e.g.
/// <c>{"title":1,"description":0}</c>. A field that is missing follows the
/// global settings, which is also what every entry did before the field choice
/// existed. A hand written value for a field is stored next to it with the
/// suffix <c>.custom</c>, e.g. <c>{"description":"我的简介"}</c>.
/// </remarks>
public static class MetadataSourcePreference
{
    /// <summary>The field is read from AniDB.</summary>
    public const int AniDB = 0;

    /// <summary>The field is read from TMDB.</summary>
    public const int Tmdb = 1;

    /// <summary>The series or episode title.</summary>
    public const string Title = "title";

    /// <summary>The series or episode description.</summary>
    public const string Description = "description";

    /// <summary>The poster, banner and fanart.</summary>
    public const string Images = "images";

    /// <summary>The cast and crew.</summary>
    public const string Cast = "cast";

    /// <summary>The tags and genres.</summary>
    public const string Tags = "tags";

    /// <summary>The studios.</summary>
    public const string Studios = "studios";

    /// <summary>Every field that can be chosen today.</summary>
    public static readonly string[] Fields = [Title, Description, Images, Cast, Tags, Studios];

    private const string CustomSuffix = ".custom";

    /// <summary>Gets the chosen source for a field, or <c>null</c> to follow the settings.</summary>
    public static int? Get(string? json, string field)
    {
        var values = Parse(json);
        if (!values.TryGetValue(field, out var element) || element.ValueKind != JsonValueKind.Number)
            return null;

        return element.TryGetInt32(out var value) ? value : null;
    }

    /// <summary>Returns the JSON with a field set to a source, or removed when <paramref name="source"/> is null.</summary>
    public static string? Set(string? json, string field, int? source)
    {
        var values = Parse(json);
        if (source is null)
            values.Remove(field);
        else
            values[field] = JsonSerializer.SerializeToElement(source.Value);

        return Serialize(values);
    }

    /// <summary>Gets the hand written value for a field, if any.</summary>
    public static string? GetCustom(string? json, string field)
    {
        var values = Parse(json);
        if (!values.TryGetValue(field + CustomSuffix, out var element) || element.ValueKind != JsonValueKind.String)
            return null;

        return element.GetString();
    }

    /// <summary>Returns the JSON with a hand written value set, or removed when <paramref name="value"/> is null or empty.</summary>
    public static string? SetCustom(string? json, string field, string? value)
    {
        var values = Parse(json);
        if (string.IsNullOrWhiteSpace(value))
            values.Remove(field + CustomSuffix);
        else
            values[field + CustomSuffix] = JsonSerializer.SerializeToElement(value);

        return Serialize(values);
    }

    /// <summary>Turns a stored source into the settings enum, defaulting to AniDB.</summary>
    public static DataSourceType ToDataSourceType(int source)
        => source == Tmdb ? DataSourceType.TMDB : DataSourceType.AniDB;

    /// <summary>
    /// The source order to walk for a field: the entry's own choice first, then
    /// the other source as a fallback, or the global order when nothing is chosen.
    /// </summary>
    public static IReadOnlyList<DataSourceType> GetSourceOrder(string? json, string field, IReadOnlyList<DataSourceType> fallback)
    {
        if (Get(json, field) is not { } preferred)
            return fallback;

        var first = ToDataSourceType(preferred);
        var second = first == DataSourceType.TMDB ? DataSourceType.AniDB : DataSourceType.TMDB;
        return [first, second];
    }

    private static Dictionary<string, JsonElement> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string? Serialize(Dictionary<string, JsonElement> values)
        => values.Count == 0 ? null : JsonSerializer.Serialize(values);
}
