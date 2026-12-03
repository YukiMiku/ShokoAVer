using System.Text.Json;
using System.Text;

namespace ShokoAver.Core;

public sealed record IdentityMatch(JsonElement[] Candidates, int? AutomaticId, string Reason);

public sealed class IdentitySearch(Func<string, CancellationToken, Task<JsonElement>> get)
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string,(DateTime Until,JsonElement Data)> cache=new();
    private readonly SemaphoreSlim searchGate=new(2);
    public async Task<JsonElement> LookupAsync(string path,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(cache.TryGetValue(path,out var hit)&&hit.Until>DateTime.UtcNow)return hit.Data;
        await searchGate.WaitAsync(ct);
        try{
            if(cache.TryGetValue(path,out hit)&&hit.Until>DateTime.UtcNow)return hit.Data;
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromSeconds(10));
            JsonElement result;
            try{result=await get(path,deadline.Token);}catch(OperationCanceledException)when(!ct.IsCancellationRequested){throw new TimeoutException("身份搜索超时，请重试。");}
            cache[path]=(DateTime.UtcNow.AddMinutes(5),result);return result;
        }finally{searchGate.Release();}
    }
    public Task<JsonElement> SearchTmdbAsync(string query, CancellationToken ct) =>
        LookupAsync("Tmdb/Show/Online/Search?includeRestricted=true&pageSize=30&query=" + Uri.EscapeDataString(query.Trim()), ct);

    public static string[] Titles(JsonElement anime) => anime.At("Titles").Rows()
        .OrderBy(t => t.Text("Language") == "ja" ? 0 : t.Text("Language") == "en" ? 1 : 2)
        .Select(t => t.Text("Name")).Prepend(anime.Text("Title"))
        .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToArray();

    private static string Normal(string value) => new(value.Normalize(NormalizationForm.FormKC).Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    public async Task<IdentityMatch> MatchAsync(JsonElement anime, CancellationToken ct)
    {
        if (anime.Int("ShokoID") > 0)
        {
            var series = await LookupAsync($"Series/{anime.Int("ShokoID")}", ct);
            var links = series.At("IDs", "TMDB", "Show").Rows().Select(x => x.Int()).Where(x => x > 0).Distinct().ToArray();
            if (series.Int("IDs", "AniDB") == anime.Int("ID") && links.Length == 1)
            {
                var known = await LookupAsync($"Tmdb/Show/Online/{links[0]}", ct);
                if (known.Int("ID") == links[0]) return new([known], links[0], "沿用该 AniDB 作品已有的 TMDB 对应关系");
            }
        }
        var titles = Titles(anime); var results = new Dictionary<int, JsonElement>();
        var incomplete=false;
        var searches=await Task.WhenAll(titles.Select(async title=>{try{return (await SearchTmdbAsync(title,ct)).Rows();}catch(Exception ex)when(ex is TimeoutException or HttpRequestException or ShokoApiException){incomplete=true;return Array.Empty<JsonElement>();}}));
        foreach(var rows in searches)foreach(var row in rows)if(row.Int("ID")>0)results[row.Int("ID")]=row;
        var year = anime.Text("AirDate");
        var exact = results.Values.Where(r => titles.Any(t => Normal(t) == Normal(r.Text("Title")) || Normal(t) == Normal(r.Text("OriginalTitle"))))
            .Where(r => year.Length >= 4 && r.Text("FirstAiredAt").Length >= 4 && year[..4] == r.Text("FirstAiredAt")[..4]).ToArray();
        return new(results.Values.ToArray(), !incomplete && exact.Length == 1 ? exact[0].Int("ID") : null,
            incomplete ? "部分查询超时或失败，已保留返回的候选，请手动核对或重试" : exact.Length == 1 ? "名称与首播年份一致，已自动选用；确认身份前可修改" : results.Count == 0 ? "未找到 TMDB 候选，可只使用 AniDB 主身份" : "已按 AniDB 别名找到候选，请核对后选择 TMDB");
    }
}
