using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace ShokoAver.Jav;

public sealed class JavEngine : IDisposable
{
    private readonly Dictionary<string, IJavSource> sources;
    public ConcurrentDictionary<string, string> Health { get; } = new();
    public JavEngine(Uri? proxy = null) { sources = new() { ["dmm"] = new DmmSource(proxy), ["javbus"] = new HtmlJavSource("javbus", proxy), ["jav321"] = new HtmlJavSource("jav321", proxy) }; }
    public async Task<IReadOnlyList<JavMovie>> SearchAsync(string query, IEnumerable<string> order, IProgress<string>? progress, CancellationToken ct)
    {
        var movies = new Dictionary<string, JavMovie>(StringComparer.OrdinalIgnoreCase); var number = Regex.IsMatch(query.Trim(), @"^[A-Za-z]+[- _]?\d+$"); var failures = 0;
        foreach (var name in order.Where(sources.ContainsKey))
        {
            ct.ThrowIfCancellationRequested(); progress?.Report($"正在查询 {name}…");
            try
            {
                IReadOnlyList<JavMovie> rows;
                if (number) { var movie = await sources[name].FindAsync(query, ct); rows = movie is null ? [] : [movie]; } else rows = await sources[name].SearchAsync(query, 12, ct);
                Health[name] = rows.Count > 0 ? "正常" : "无匹配";
                foreach (var m in rows) { if (!movies.TryGetValue(m.Number, out var old)) movies[m.Number] = m; else movies[m.Number] = old with { Description = old.Description.Length == 0 ? m.Description : old.Description, Actors = old.Actors.Union(m.Actors).ToArray(), Tags = old.Tags.Union(m.Tags).ToArray(), Maker = old.Maker.Length == 0 ? m.Maker : old.Maker, Cover = old.Cover ?? m.Cover }; }
                if (number && movies.Count > 0) break;
            }
            catch (Exception e) when (e is JavSourceException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { failures++; Health[name] = "连接或解析失败"; progress?.Report($"{name} 暂不可用，尝试下一个来源。"); }
        }
        if (movies.Count == 0 && failures > 0) throw new JavSourceException("来源连接失败或受到站点限制，请检查代理和来源状态。");
        return movies.Values.ToArray();
    }
    public void Dispose() { foreach (var s in sources.Values.OfType<IDisposable>()) s.Dispose(); }
}
