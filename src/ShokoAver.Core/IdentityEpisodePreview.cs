using System.Text.Json;

namespace ShokoAver.Core;

public sealed record IdentityEpisodeRow(string AniDbNumber, string AniDbTitle, string AniDbId,
    string TmdbNumber, string TmdbTitle, string TmdbId, string State);

public static class IdentityEpisodePreview
{
    public static IdentityEpisodeRow[] AniDb(int animeId, int? showId, JsonElement[] animeEpisodes,
        JsonElement[] tmdbEpisodes, JsonElement[] links)
    {
        var result = new List<IdentityEpisodeRow>(); var used = new HashSet<int>();
        var targets = tmdbEpisodes.Where(e => e.Int("ID") > 0).GroupBy(e => e.Int("ID")).ToDictionary(g => g.Key, g => g.First());
        foreach (var ep in animeEpisodes.OrderBy(e => e.Text("Type") == "Episode" ? 0 : 1).ThenBy(e => e.Text("Type")).ThenBy(e => e.Int("EpisodeNumber")))
        {
            var matches = links.Where(l => showId.HasValue && l.Int("AnidbAnimeID") == animeId && l.Int("TmdbShowID") == showId && l.Int("AnidbEpisodeID") == ep.Int("ID") && l.Int("TmdbEpisodeID") > 0)
                .Select(l => l.Int("TmdbEpisodeID")).Distinct().ToArray();
            var number = ep.Text("Type") + " " + ep.Int("EpisodeNumber");
            if (matches.Length == 0) result.Add(new(number, ep.Text("Title"), ep.Int("ID").ToString(), "—", "—", "—", showId.HasValue ? "未建立逐集对应（保留 AniDB 编号）" : "仅 AniDB"));
            foreach (var id in matches)
            {
                used.Add(id); var target = targets.GetValueOrDefault(id);
                result.Add(new(number, ep.Text("Title"), ep.Int("ID").ToString(), target.ValueKind == JsonValueKind.Object ? $"S{target.Int("SeasonNumber"):00}E{target.Int("EpisodeNumber"):00}" : "—", target.Text("Title"), id.ToString(), target.ValueKind == JsonValueKind.Object ? "已有对应" : "已有对应，TMDB 分集资料缺失"));
            }
        }
        foreach (var ep in tmdbEpisodes.Where(e => !used.Contains(e.Int("ID"))).OrderBy(e => e.Int("SeasonNumber")).ThenBy(e => e.Int("EpisodeNumber")))
            result.Add(new("—", "—", "—", $"S{ep.Int("SeasonNumber"):00}E{ep.Int("EpisodeNumber"):00}", ep.Text("Title"), ep.Int("ID").ToString(), "TMDB 未对应当前 AniDB 作品"));
        return result.ToArray();
    }

    public static IdentityEpisodeRow[] ApplyEdits(IdentityEpisodeRow[] rows, IReadOnlyDictionary<int,int> edits)
    {
        var targets=rows.Where(r=>int.TryParse(r.TmdbId,out _)).GroupBy(r=>r.TmdbId).ToDictionary(g=>int.Parse(g.Key),g=>g.First());
        var output=new List<IdentityEpisodeRow>();
        foreach(var group in rows.Where(r=>int.TryParse(r.AniDbId,out _)).GroupBy(r=>int.Parse(r.AniDbId)))
        {
            if(!edits.TryGetValue(group.Key,out var id)){output.AddRange(group);continue;}
            var row=group.First();
            if(id==0)output.Add(row with{TmdbId="—",TmdbNumber="—",TmdbTitle="—",State="手动不链接（待保存）"});
            else{if(!targets.TryGetValue(id,out var target))throw new ArgumentException("所选 TMDB 分集不属于本次预览。");output.Add(row with{TmdbId=target.TmdbId,TmdbNumber=target.TmdbNumber,TmdbTitle=target.TmdbTitle,State="手动链接（待保存）"});}
        }
        var used=output.Select(r=>r.TmdbId).ToHashSet();
        output.AddRange(targets.Values.Where(r=>!used.Contains(r.TmdbId)).Select(r=>r with{AniDbId="—",AniDbNumber="—",AniDbTitle="—",State="TMDB 未对应当前 AniDB 作品"}));
        return output.ToArray();
    }

    public static async Task<IdentityEpisodeRow[]> LoadAniDbAsync(ShokoClient client, int animeId, int? tmdbId, CancellationToken ct)
    {
        var episodes = await client.AllAsync($"Series/AniDB/{animeId}/Episode?includeMissing=True&includeUnaired=True&includeHidden=True", ct);
        if (episodes.Length == 0) throw new InvalidOperationException("AniDB 分集资料尚未就绪，请稍后重新预览；身份尚未确认。");
        var tmdb = tmdbId.HasValue ? await client.AllAsync($"Tmdb/Show/{tmdbId}/Episode?includeHidden=True", ct) : [];
        var links = tmdbId.HasValue ? await client.AllAsync($"Tmdb/Show/{tmdbId}/Episode/CrossReferences", ct) : [];
        return AniDb(animeId, tmdbId, episodes, tmdb, links);
    }
}
