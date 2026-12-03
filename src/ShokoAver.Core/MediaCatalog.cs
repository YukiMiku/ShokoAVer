using System.Text.Json;

namespace ShokoAver.Core;

// UI-independent classification. Database ownership stays with each provider.
public enum Audience { Unclassified, General, Adult }
public static class MediaClassification
{
    public static Audience FromProvider(JsonElement metadata)
    {
        foreach (var field in new[] { "Restricted", "IsAdult", "Adult" })
        {
            var value = metadata.At(field);
            if (value.ValueKind == JsonValueKind.True) return Audience.Adult;
        }
        return new[] { "Restricted", "IsAdult", "Adult" }.Any(f => metadata.At(f).ValueKind == JsonValueKind.False)
            ? Audience.General : Audience.Unclassified;
    }
}
public sealed record CatalogSeries(JsonElement Series, JsonElement Provider, Audience Audience)
{
    public int Id => Series.Int("IDs", "ID");
}
public sealed record CatalogSnapshot(CatalogSeries[] Items, bool Cached);
public sealed class ShokoCatalog(ShokoClient client)
{
    public async Task<CatalogSnapshot> LoadAsync(CancellationToken ct)
    {
        var list = await client.SeriesAsync(ct);
        using var gate = new SemaphoreSlim(6);
        var rows = await Task.WhenAll(list.Rows.Select(async series =>
        {
            await gate.WaitAsync(ct);
            try
            {
                var id = series.Int("IDs", "ID");
                var provider = await client.CachedMetadataAsync($"Series/{id}/AniDB", list.Cached, ct);
                var audience = MediaClassification.FromProvider(provider);
                if (audience == Audience.Unclassified)
                {
                    var tmdb = series.At("IDs", "TMDB", "Show").Rows().FirstOrDefault();
                    if (tmdb.ValueKind == JsonValueKind.Number)
                        audience = MediaClassification.FromProvider(await client.CachedMetadataAsync($"Tmdb/Show/{tmdb.GetInt32()}", list.Cached, ct));
                }
                return new CatalogSeries(series, provider, audience);
            }
            finally { gate.Release(); }
        }));
        return new CatalogSnapshot(rows, list.Cached);
    }
}
