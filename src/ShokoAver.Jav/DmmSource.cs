using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ShokoAver.Jav;

/// <summary>Independent DMM transport. Never accepts or forwards Shoko credentials.</summary>
public sealed partial class DmmSource : IJavSource, IDisposable
{
    private const string Endpoint = "https://api.video.dmm.co.jp/graphql";
    private readonly HttpClient client;
    private readonly SemaphoreSlim gate = new(1, 1);
    private DateTimeOffset nextRequest;
    public string Name => "dmm";

    public DmmSource(Uri? proxy = null)
    {
        var cookies = new CookieContainer();
        cookies.Add(new Cookie("age_check_done", "1", "/", ".dmm.co.jp"));
        var handler = new SocketsHttpHandler
        {
            UseProxy = proxy is not null,
            Proxy = JavHttp.Proxy(proxy),
            CookieContainer = cookies,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(15),
            AllowAutoRedirect = false
        };
        client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(40) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 ShokoAver/0.1");
        client.DefaultRequestHeaders.Referrer = new Uri("https://video.dmm.co.jp/");
        client.DefaultRequestHeaders.Add("Origin", "https://video.dmm.co.jp");
    }

    public static string NormalizeNumber(string input)
    {
        var m = NumberPattern().Match(input.Trim());
        if (!m.Success) throw new ArgumentException("invalid_number");
        return $"{m.Groups[1].Value.ToUpperInvariant()}-{m.Groups[2].Value.TrimStart('0').PadLeft(3, '0')}";
    }

    public async Task<JavMovie?> FindAsync(string number, CancellationToken cancellationToken)
    {
        try { return await FindGraphQlAsync(number, cancellationToken) ?? await FindHtmlAsync(number, cancellationToken); }
        catch (JavSourceException) { var fallback = await FindHtmlAsync(number, cancellationToken); if (fallback is not null) return fallback; throw; }
    }
    private async Task<JavMovie?> FindGraphQlAsync(string number, CancellationToken cancellationToken)
    {
        var normalized = NormalizeNumber(number);
        var parts = normalized.Split('-');
        var hint = "";
        var table = Path.Combine(AppContext.BaseDirectory, "assets", "dmm_prefix_table.json");
        if (File.Exists(table))
        {
            using var prefixes = JsonDocument.Parse(File.ReadAllText(table));
            if (prefixes.RootElement.TryGetProperty("makers", out var makers)) foreach (var maker in makers.EnumerateObject())
                    if (maker.Value.TryGetProperty(parts[0].ToLowerInvariant(), out var p) && p.TryGetProperty("dmm_prefix", out var h) && h.ValueKind == JsonValueKind.String) hint = h.GetString() ?? "";
        }
        var cid = hint + parts[0].ToLowerInvariant() + parts[1].PadLeft(5, '0');
        var movie = await DetailAsync(cid, cancellationToken);
        if (Matches(movie, normalized)) return movie;
        using var search = await QueryAsync("query AvSearch($limit:Int!,$sort:ContentSearchPPVSort!,$queryWord:String){legacySearchPPV(limit:$limit,sort:$sort,queryWord:$queryWord){result{contents{id}}}}",
            new { limit = 5, sort = "RELEASE_DATE", queryWord = normalized }, cancellationToken);
        if (search.RootElement.TryGetProperty("data", out var data) &&
            data.TryGetProperty("legacySearchPPV", out var list) && list.ValueKind == JsonValueKind.Object)
        {
            foreach (var item in list.GetProperty("result").GetProperty("contents").EnumerateArray())
            {
                var candidate = item.GetProperty("id").GetString()!;
                if (candidate == cid) continue;
                movie = await DetailAsync(candidate, cancellationToken);
                if (Matches(movie, normalized)) return movie;
            }
        }
        return null;
    }

    private static bool Matches(JavMovie? movie, string normalized)
    {
        if (movie is null) return false;
        try { return NormalizeNumber(movie.Number) == normalized; }
        catch (ArgumentException) { return false; }
    }

    private async Task<JavMovie?> DetailAsync(string cid, CancellationToken ct)
    {
        const string query = "query ContentPageData($id:ID!){ppvContent(id:$id){id title description packageImage{largeUrl} makerReleasedAt duration actresses{name} maker{name} makerContentId directors{name} label{name} series{name}}}";
        using var document = await QueryAsync(query, new { id = cid }, ct);
        if (!document.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("ppvContent", out var item) || item.ValueKind != JsonValueKind.Object) return null;
        var title = Text(item, "title");
        if (string.IsNullOrWhiteSpace(title)) throw new JavSourceException("dmm_invalid_detail");
        var coverText = item.TryGetProperty("packageImage", out var image) ? Text(image, "largeUrl") : "";
        var cover = Uri.TryCreate(coverText, UriKind.Absolute, out var uri) && uri.Scheme == "https" ? uri : null;
        var actors = item.TryGetProperty("actresses", out var cast) && cast.ValueKind == JsonValueKind.Array
            ? cast.EnumerateArray().Select(a => Text(a, "name")).Where(n => n.Length > 0).ToArray() : [];
        var movie = new JavMovie(Text(item, "makerContentId"), cid, title, actors,
            item.TryGetProperty("maker", out var maker) ? Text(maker, "name") : "",
            Text(item, "makerReleasedAt").Split('T')[0], cover, Text(item, "description"), [],
            item.TryGetProperty("duration", out var duration) && duration.ValueKind == JsonValueKind.Number && duration.TryGetInt32(out var seconds) ? seconds / 60 : null, Name)
        {
            Director = item.TryGetProperty("directors", out var directors) && directors.ValueKind == JsonValueKind.Array ? string.Join(" / ", directors.EnumerateArray().Select(a => Text(a, "name"))) : "",
            Label = item.TryGetProperty("label", out var label) ? Text(label, "name") : "",
            Series = item.TryGetProperty("series", out var series) ? Text(series, "name") : "",
            DetailUrl = $"https://video.dmm.co.jp/av/content/?id={cid}"
        };
        try
        {
            using var extras = await QueryAsync("query Extras($id:ID!){ppvContent(id:$id){genres{name} sampleImages{imageUrl}} reviewSummary(contentId:$id){average}}", new { id = cid }, ct);
            var e = extras.RootElement.GetProperty("data"); var content = e.GetProperty("ppvContent");
            movie = movie with
            {
                Tags = content.GetProperty("genres").EnumerateArray().Select(g => Text(g, "name")).ToArray(),
                Samples = content.GetProperty("sampleImages").EnumerateArray().Select(g => Text(g, "imageUrl")).ToArray(),
                Rating = e.TryGetProperty("reviewSummary", out var review) && review.ValueKind == JsonValueKind.Object && review.TryGetProperty("average", out var avg) && avg.ValueKind == JsonValueKind.Number && avg.TryGetDouble(out var rating) ? rating : null
            };
        }
        catch (JavSourceException) { }
        return movie;
    }

    public async Task<IReadOnlyList<JavMovie>> SearchAsync(string keyword, int limit, CancellationToken ct)
    {
        using var result = await QueryAsync("query AvSearch($limit:Int!,$sort:ContentSearchPPVSort!,$queryWord:String){legacySearchPPV(limit:$limit,sort:$sort,queryWord:$queryWord){result{contents{id}}}}", new { limit = Math.Clamp(limit, 1, 30), sort = "RELEASE_DATE", queryWord = keyword }, ct);
        var movies = new List<JavMovie>(); var data = result.RootElement.GetProperty("data").GetProperty("legacySearchPPV"); if (data.ValueKind != JsonValueKind.Object) return movies;
        foreach (var row in data.GetProperty("result").GetProperty("contents").EnumerateArray())
        {
            var movie = await DetailAsync(row.GetProperty("id").GetString()!, ct); if (movie is not null) movies.Add(movie);
        }
        return movies;
    }

    public async Task<byte[]> FetchCoverAsync(Uri cover, CancellationToken ct)
    {
        if (cover.Scheme != "https" || !(cover.Host.EndsWith(".dmm.co.jp", StringComparison.OrdinalIgnoreCase) ||
            cover.Host.EndsWith(".dmm.com", StringComparison.OrdinalIgnoreCase)))
            throw new JavSourceException("dmm_untrusted_cover_host");
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, cover), ct);
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        if (bytes.Length < 16 || bytes.Length > 20 * 1024 * 1024) throw new JavSourceException("dmm_invalid_cover");
        return bytes;
    }

    private async Task<JsonDocument> QueryAsync(string query, object variables, CancellationToken ct)
    {
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, Endpoint)
        { Content = JsonContent.Create(new { query, variables }) }, ct);
        JsonDocument document;
        try { document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)); }
        catch (JsonException) { throw new JavSourceException("dmm_invalid_json"); }
        if (document.RootElement.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
        { document.Dispose(); throw new JavSourceException("dmm_graphql_error"); }
        return document;
    }

    private async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> request, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                var delay = nextRequest - DateTimeOffset.UtcNow;
                if (delay > TimeSpan.Zero) await Task.Delay(delay, ct);
                using var message = request();
                HttpResponseMessage response;
                try { response = await client.SendAsync(message, ct); }
                catch (HttpRequestException) { throw new JavSourceException("dmm_network_error"); }
                catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new JavSourceException("dmm_timeout"); }
                nextRequest = DateTimeOffset.UtcNow.AddSeconds(1);
                var status = (int)response.StatusCode;
                if (attempt < 2 && (status == 429 || status >= 500))
                {
                    var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2 << attempt);
                    response.Dispose();
                    await Task.Delay(wait > TimeSpan.FromSeconds(30) ? TimeSpan.FromSeconds(30) : wait, ct);
                    continue;
                }
                if (!response.IsSuccessStatusCode)
                { response.Dispose(); throw new JavSourceException(status is 403 or 429 or 503 ? "dmm_blocked" : "dmm_http_error", status); }
                return response;
            }
        }
        finally { gate.Release(); }
    }

    private static string Text(JsonElement item, string key) => item.ValueKind == JsonValueKind.Object &&
        item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    [GeneratedRegex("^([A-Za-z]+)[- _]?(\\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();
    public void Dispose() { client.Dispose(); gate.Dispose(); }
}
