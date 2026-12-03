using System.Net;
using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace ShokoAver.Jav;

public sealed class HtmlJavSource : IJavSource, IDisposable
{
    public string Name { get; }
    private readonly HttpClient http;
    private readonly Uri origin;
    private readonly SemaphoreSlim gate = new(1);
    public HtmlJavSource(string name, Uri? proxy = null)
    {
        Name = name; origin = new Uri(name == "javbus" ? "https://www.javbus.com" : "https://www.jav321.com");
        var webProxy = JavHttp.Proxy(proxy);
        http = new HttpClient(new SocketsHttpHandler { UseProxy = proxy is not null, Proxy = webProxy, AutomaticDecompression = DecompressionMethods.All, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Safari/605.1.15");
        http.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml"); http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("zh-TW,ja;q=0.9"); http.DefaultRequestHeaders.Referrer = origin;
    }
    private async Task<string?> GetAsync(string path, string? search, CancellationToken ct)
    {
        await gate.WaitAsync(ct); try
        {
            await Task.Delay(700, ct);
            using var response = await JavHttp.SendAsync(http,new Uri(origin,path),search,ct,origin.Host); if (response.StatusCode == HttpStatusCode.NotFound) return null;
            if (!response.IsSuccessStatusCode) throw new JavSourceException(Name + "_http_error", (int)response.StatusCode);
            return await response.Content.ReadAsStringAsync(ct);
        }
        catch (HttpRequestException) { throw new JavSourceException(Name + "_network_error"); }
        finally { gate.Release(); }
    }
    public async Task<JavMovie?> FindAsync(string number, CancellationToken ct)
    {
        number = DmmSource.NormalizeNumber(number);
        string? html = null;
        if (Name == "jav321")
        {
            var parts = number.Split('-'); html = await GetAsync("/video/" + parts[0].ToLowerInvariant() + parts[1].PadLeft(5, '0'), null, ct);
            if (html is not null) { var direct = new HtmlDocument(); direct.LoadHtml(html); if (direct.DocumentNode.SelectSingleNode("//h3") == null) html = null; }
        }
        html ??= await GetAsync(Name == "javbus" ? "/" + number : "/search", Name == "jav321" ? number : null, ct); if (html is null) return null;
        var doc = new HtmlDocument(); doc.LoadHtml(html);
        if (Name == "jav321" && doc.DocumentNode.SelectSingleNode("//h3") == null) { var href = doc.DocumentNode.SelectSingleNode("//a[contains(@href,'/video/')]")?.GetAttributeValue("href", ""); if (string.IsNullOrEmpty(href)) return null; html = await GetAsync(href, null, ct); if (html is null) return null; }
        return Parse(html, number, Name, origin);
    }
    public static JavMovie? Parse(string html, string number, string name, Uri origin)
    {
        var doc = new HtmlDocument(); doc.LoadHtml(html); var root = doc.DocumentNode;
        var titleNode = root.SelectSingleNode("//h3"); if (titleNode is null) throw new JavSourceException(name + "_unrecognized_page");
        var identifiers = Regex.Matches(titleNode.InnerText, @"[A-Za-z]{2,10}[-_ ]?\d{2,6}").Select(m => DmmSource.NormalizeNumber(m.Value)).ToArray();
        if (identifiers.Length > 0 && !identifiers.Contains(DmmSource.NormalizeNumber(number))) return null;
        foreach (var small in titleNode.SelectNodes(".//small") ?? Enumerable.Empty<HtmlNode>()) small.Remove();
        string Clean(string? s) => HtmlEntity.DeEntitize(s ?? "").Trim();
        var title = Regex.Replace(Clean(titleNode.InnerText), "^" + Regex.Escape(number) + @"\s*", "", RegexOptions.IgnoreCase);
        string[] Names(string kind) => (root.SelectNodes($"//a[contains(@href,'/{kind}/')]") ?? Enumerable.Empty<HtmlNode>()).Select(a => Clean(a.InnerText)).Where(t => t.Length > 0).Distinct().ToArray();
        string Field(params string[] labels)
        {
            if (name == "javbus") foreach (var p in root.SelectNodes("//div[contains(@class,'info')]/p") ?? Enumerable.Empty<HtmlNode>()) foreach (var l in labels) if (Clean(p.InnerText).StartsWith(l, StringComparison.OrdinalIgnoreCase)) return Clean(p.SelectSingleNode(".//a")?.InnerText ?? p.InnerText).Replace(l, "").Trim(':', '：', ' ');
            foreach (var b in root.SelectNodes("//b") ?? Enumerable.Empty<HtmlNode>()) foreach (var label in labels) if (Clean(b.InnerText).Trim(':', '：') == label) { var values = ""; for (var n = b.NextSibling; n != null && n.Name != "b"; n = n.NextSibling) values += n.InnerText; if (values.Length > 0) return Clean(values).Trim(':', '：', ' '); }
            return "";
        }
        var cover = name == "javbus" ? root.SelectSingleNode("//a[contains(@class,'bigImage')]")?.GetAttributeValue("href", "") : root.SelectSingleNode("//div[contains(@class,'col-md-3')]//img")?.GetAttributeValue("src", "");
        Uri? image = null; if (!string.IsNullOrEmpty(cover)) { var uri = new Uri(origin, cover.Replace("ps.jpg", "pl.jpg")); image = uri.Scheme == "http" ? new UriBuilder(uri) { Scheme = "https", Port = -1 }.Uri : uri; }
        var date = Regex.Match(Field("發行日期", "発売日", "Release Date") + html, @"\d{4}-\d{2}-\d{2}").Value;
        var duration = Regex.Match(Field("長度", "収録時間", "Length"), @"\d+").Value;
        var description = (root.SelectNodes("//div[contains(@class,'panel-body')]//div[contains(@class,'col-md-12')]") ?? Enumerable.Empty<HtmlNode>()).Select(n => Clean(n.InnerText)).FirstOrDefault(t => t.Length > 20) ?? "";
        var actorNames = Names("star"); if (actorNames.Length == 0) actorNames = (root.SelectNodes("//a[contains(@href,'/actress/')]") ?? Enumerable.Empty<HtmlNode>()).Select(n => Clean(n.InnerText)).Where(s => s.Length > 0).Distinct().ToArray();
        var ratingText = Regex.Match(Field("平均評価"), @"[0-9]+(?:\.[0-9]+)?").Value;
        var samples = (root.SelectNodes("//*[@id='sample-waterfall']//a[@href] | //a[contains(@href,'/snapshot/')]/img") ?? Enumerable.Empty<HtmlNode>()).Select(n => new Uri(origin, n.GetAttributeValue(n.Name == "img" ? "src" : "href", "")).AbsoluteUri).Distinct().ToArray();
        return new JavMovie(number, number.ToLowerInvariant(), title, actorNames, Field("製作商", "メーカー", "Studio"), date, image, description, Names("genre"), int.TryParse(duration, out var minutes) ? minutes : null, name)
        { Director = Field("導演", "監督", "Director"), Label = Field("發行商", "レーベル", "Label"), Series = Field("系列", "シリーズ", "Series"), Samples = samples, Rating = double.TryParse(ratingText, System.Globalization.CultureInfo.InvariantCulture, out var rating) ? rating : null, DetailUrl = new Uri(origin, name == "javbus" ? "/" + number : "/video/" + number.ToLowerInvariant()).AbsoluteUri };
    }
    public async Task<IReadOnlyList<JavMovie>> SearchAsync(string keyword, int limit, CancellationToken ct)
    {
        var html = await GetAsync(Name == "javbus" ? "/search/" + Uri.EscapeDataString(keyword).Replace("%20", "+") : "/search", Name == "jav321" ? keyword : null, ct); if (html is null) return [];
        var doc = new HtmlDocument(); doc.LoadHtml(html); var results = new List<JavMovie>(); var seen = new HashSet<string>();
        foreach (var a in doc.DocumentNode.SelectNodes(Name == "javbus" ? "//a[contains(@class,'movie-box')]" : "//a[contains(@href,'/video/')]") ?? Enumerable.Empty<HtmlNode>())
        {
            ct.ThrowIfCancellationRequested(); var m = Regex.Match(a.GetAttributeValue("href", "") + " " + a.InnerText, @"[A-Za-z]{2,10}[-_]?\d{2,6}"); if (!m.Success) continue;
            var number = DmmSource.NormalizeNumber(m.Value); if (!seen.Add(number)) continue; var movie = await FindAsync(number, ct); if (movie is not null) results.Add(movie); if (results.Count >= limit) break;
        }
        return results;
    }
    public void Dispose() { http.Dispose(); gate.Dispose(); }
}
