using System.Text.Json;

namespace ShokoAver.Core;

public static class TmdbArtwork
{
    public static int[] ShowIds(JsonElement series) => series.At("IDs", "TMDB", "Show").Rows()
        .Select(x => x.ValueKind == JsonValueKind.Number ? x.Int() : x.Int("ID"))
        .Append(series.Int("IdentitySource") == 1 ? series.Int("IdentityProviderID") : 0)
        .Where(id => id > 0).Distinct().ToArray();

    public static async Task QueueAsync(ShokoClient client, IEnumerable<int> showIds, CancellationToken ct)
    {
        foreach (var id in showIds.Where(id => id > 0).Distinct())
            await client.SendAsync($"Tmdb/Show/{id}/Action/DownloadImages", HttpMethod.Post,
                new { Immediate = false, Force = false }, ct);
    }
}
