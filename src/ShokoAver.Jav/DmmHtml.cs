using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace ShokoAver.Jav;
public sealed partial class DmmSource
{
    private async Task<JavMovie?> FindHtmlAsync(string number, CancellationToken ct)
    {
        var normalized = NormalizeNumber(number); var parts = normalized.Split('-'); var cid = parts[0].ToLowerInvariant() + parts[1].PadLeft(5, '0');
        var url = new Uri("https://video.dmm.co.jp/av/content/?id=" + cid);
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, url), ct);
        var html = await response.Content.ReadAsStringAsync(ct); var doc = new HtmlDocument(); doc.LoadHtml(html); var root = doc.DocumentNode;
        string Meta(string name) => HtmlEntity.DeEntitize(root.SelectSingleNode($"//meta[@property='{name}' or @name='{name}']")?.GetAttributeValue("content", "") ?? "").Trim();
        string Clean(string? value) => HtmlEntity.DeEntitize(value ?? "").Trim();
        var title = Clean(root.SelectSingleNode("//h1")?.InnerText); if (title.Length == 0) title = Meta("og:title"); var image = Meta("og:image");
        if (!Uri.TryCreate(image, UriKind.Absolute, out var cover) || cover.Scheme != "https" || !cover.AbsoluteUri.Contains(cid, StringComparison.OrdinalIgnoreCase) || title.Length == 0) return null;
        string Field(params string[] labels) { foreach (var row in root.SelectNodes("//tr") ?? Enumerable.Empty<HtmlNode>()) { var cells = row.SelectNodes("./td|./th"); if (cells is null || cells.Count < 2) continue; if (labels.Any(l => Clean(cells[0].InnerText).Contains(l))) return Clean(cells[1].InnerText); } return ""; }
        string[] Links(string name) => (root.SelectNodes($"//a[contains(@href,'{name}')]") ?? Enumerable.Empty<HtmlNode>()).Select(n => Clean(n.InnerText)).Where(n => n.Length > 0).Distinct().ToArray();
        var description = Meta("description"); var date = Regex.Match(Field("配信開始日", "商品発売日", "発売日"), @"\d{4}[-/]\d{2}[-/]\d{2}").Value.Replace('/', '-');
        return new JavMovie(normalized, cid, title, Links("actress"), Field("メーカー"), date, cover, description, Links("genre"), int.TryParse(Regex.Match(Field("収録時間"), @"\d+").Value, out var runtime) ? runtime : null, Name) { Director = Field("監督"), Label = Field("レーベル"), Series = Field("シリーズ"), DetailUrl = url.AbsoluteUri };
    }
}
