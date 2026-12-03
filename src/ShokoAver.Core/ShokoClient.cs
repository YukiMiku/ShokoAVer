using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ShokoAver.Core;

public sealed class ShokoClient : IDisposable
{
    private readonly HttpClient http;
    private readonly string cache;
    private readonly SemaphoreSlim imageGate = new(6);
    public Uri Address { get; }
    public string Key { get; }
    public ShokoClient(string address, string key, string cacheRoot, HttpMessageHandler? handler = null)
    {
        Address = new Uri(address.TrimEnd('/') + "/"); Key = key;
        if (Address.Scheme != "https" && !(Address.Scheme == "http" && Address.IsLoopback)) throw new ArgumentException("远程连接必须使用 HTTPS；本机可使用 HTTP。");
        if (Address.UserInfo.Length > 0 || Address.Query.Length > 0) throw new ArgumentException("服务器地址不能含凭据或查询参数。");
        http = new HttpClient(handler ?? new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { BaseAddress = Address, Timeout = TimeSpan.FromSeconds(75) };
        if (key.Length > 0) http.DefaultRequestHeaders.Add("apikey", key);
        cache = Path.Combine(cacheRoot, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Address.AbsoluteUri)))[..16]); Directory.CreateDirectory(cache);
    }
    public async Task<JsonElement> SendAsync(string path, HttpMethod? method = null, object? body = null, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request, ct);
        if(response.StatusCode==HttpStatusCode.BadRequest&&path.StartsWith("File/",StringComparison.OrdinalIgnoreCase))
        {
            var error=await response.Content.ReadAsStringAsync(ct);
            if(error.Contains("Unable to remove AniDB cross-reference",StringComparison.Ordinal))throw new ShokoApiException("D 核心不允许替换 AniDB 官方文件关联。请选择未识别或手动匹配文件。",400);
        }
        if (!response.IsSuccessStatusCode) throw new ShokoApiException(response.StatusCode == HttpStatusCode.Unauthorized ? "需要登录或 API Key 已失效" : $"Shoko 请求未成功（{(int)response.StatusCode}）", (int)response.StatusCode);
        var text = await response.Content.ReadAsStringAsync(ct); if (text.Length == 0) return default; try { return JsonDocument.Parse(text).RootElement.Clone(); } catch (JsonException) { return JsonSerializer.SerializeToElement(text); }
    }
    public async Task<JsonElement> CachedMetadataAsync(string path, bool offline, CancellationToken ct)
    {
        var file = Path.Combine(cache, "metadata-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path))) + ".json");
        if (!offline) try { var value = await SendAsync(path, ct: ct); Files.AtomicText(file, value.GetRawText(), true); return value; }
        catch (Exception e) when (e is ShokoApiException or HttpRequestException) { }
        if (File.Exists(file)) try { return JsonDocument.Parse(await File.ReadAllTextAsync(file, ct)).RootElement.Clone(); } catch (JsonException) { }
        return default;
    }
    public async Task<JsonElement[]> AllAsync(string path, CancellationToken ct = default)
    {
        var results = new List<JsonElement>(); for (var page = 1; page < 10000; page++)
        {
            var r = await SendAsync(path + (path.Contains('?') ? '&' : '?') + $"pageSize=100&page={page}", ct: ct);
            var rows = r.Rows(); results.AddRange(rows); if (r.ValueKind == JsonValueKind.Array || rows.Length == 0 || results.Count >= r.Int("Total")) break;
        }
        return results.ToArray();
    }
    public async Task<(JsonElement[] Rows, bool Cached)> SeriesAsync(CancellationToken ct)
    {
        var file = Path.Combine(cache, "series.json"); try { var rows = await AllAsync("Series", ct); Files.AtomicText(file, JsonSerializer.Serialize(rows), true); return (rows, false); }
        catch (Exception) when (!ct.IsCancellationRequested && File.Exists(file)) { return (JsonSerializer.Deserialize<JsonElement[]>(File.ReadAllText(file)) ?? [], true); }
    }
    public async Task DeleteSeriesRecordAsync(int id, CancellationToken ct)
    {
        if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
        try { await SendAsync($"Series/{id}?deleteFiles=false&completelyRemove=false", HttpMethod.Delete, ct: ct); }
        catch (ShokoApiException e) when (e.Status == 404) { }
        // Persist the removal before any later offline view can reuse this list.
        ForgetCachedSeries(id);
        try { await SendAsync($"Series/{id}", ct: ct); }
        catch (ShokoApiException e) when (e.Status == 404) { return; }
        throw new InvalidOperationException("删除已提交，但仍能读取该系列，请刷新后核对。");
    }
    private void ForgetCachedSeries(int id)
    {
        var file = Path.Combine(cache, "series.json");
        if (File.Exists(file))
        {
            try { var rows = JsonSerializer.Deserialize<JsonElement[]>(File.ReadAllText(file)) ?? []; Files.AtomicText(file, JsonSerializer.Serialize(rows.Where(r => r.Int("IDs", "ID") != id)), true); }
            catch (JsonException) { File.Delete(file); }
        }
    }
    public async Task<string?> ImageAsync(JsonElement reference, CancellationToken ct = default)
    {
        var id = reference.Int("ID"); var source = reference.Text("Source"); var type = reference.Text("Type"); if (id <= 0 || source.Length == 0 || type.Length == 0) return null;
        if(source.Equals("Shoko",StringComparison.OrdinalIgnoreCase))return await CustomEpisodeImageAsync(id,ct);
        var path = $"Image/{Uri.EscapeDataString(source)}/{Uri.EscapeDataString(type)}/{id}";
        var file = Path.Combine(cache, $"{source}-{type}-{id}.img"); if (File.Exists(file)) return file;
        await imageGate.WaitAsync(ct); try { if (File.Exists(file)) return file; var bytes = await http.GetByteArrayAsync(path, ct); Files.AtomicBytes(file, bytes, false); return file; } catch (HttpRequestException) { return null; } finally { imageGate.Release(); }
    }
    public async Task UploadEpisodeAsync(int id, string file, CancellationToken ct)
    {
        using var form = new MultipartFormDataContent(); await using var stream = File.OpenRead(file); form.Add(new StreamContent(stream), "file", Path.GetFileName(file));
        using var response = await http.PostAsync($"/api/local/episodes/{id}/image", form, ct); if (!response.IsSuccessStatusCode) throw new ShokoApiException("上传图片失败，请检查管理员权限、图片格式和文件大小。", (int)response.StatusCode);
    }
    public async Task<string?> CustomEpisodeImageAsync(int id, CancellationToken ct)
    {
        try { using var r = await http.GetAsync($"/api/local/episodes/{id}/image", ct); if (!r.IsSuccessStatusCode) return null; var bytes = await r.Content.ReadAsByteArrayAsync(ct); var file = Path.Combine(cache, $"custom-{id}-{Convert.ToHexString(SHA256.HashData(bytes))[..12]}.img"); Files.AtomicBytes(file, bytes, false); return file; } catch (HttpRequestException) { return null; }
    }
    public void Dispose() { http.Dispose(); imageGate.Dispose(); }
}
