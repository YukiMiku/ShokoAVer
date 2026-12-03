using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ShokoAver.Core;

public sealed class ShokoApiException(string code, int status) : Exception(code)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}

/// <summary>Uses the D fork's public API; never writes Shoko tables directly.</summary>
public sealed class ShokoIdentityClient : IDisposable
{
    private readonly HttpClient client;
    public ShokoIdentityClient(Uri address, string apiKey)
        : this(address, apiKey, new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { }

    internal ShokoIdentityClient(Uri address, string apiKey, HttpMessageHandler handler)
    {
        if (address.Scheme != "https" && !(address.Scheme == "http" && address.IsLoopback))
            throw new ArgumentException("shoko_https_or_loopback_required");
        if (!string.IsNullOrEmpty(address.UserInfo) || !string.IsNullOrEmpty(address.Query))
            throw new ArgumentException("shoko_credentials_not_allowed_in_url");
        client = new HttpClient(handler)
        { BaseAddress = address, Timeout = TimeSpan.FromMinutes(2) };
        client.DefaultRequestHeaders.Add("apikey", apiKey);
    }

    public async Task EnsureAniDbAnimeAsync(int animeId,CancellationToken ct)
    {
        if(animeId<=0)throw new ArgumentOutOfRangeException(nameof(animeId));
        using var local=await client.GetAsync($"Series/AniDB/{animeId}",ct);
        if(local.IsSuccessStatusCode)return;
        if(local.StatusCode!=HttpStatusCode.NotFound)throw new ShokoApiException("读取 AniDB 本地元数据失败；未开始下载或确认身份。",(int)local.StatusCode);
        using var refresh=await client.PostAsync($"Series/AniDB/{animeId}/Refresh?immediate=true&createSeriesEntry=false&downloadRelations=false&skipTmdbUpdate=true",null,ct);
        if(!refresh.IsSuccessStatusCode)throw new ShokoApiException("AniDB 元数据下载请求失败；未确认身份。请查看 AniDB 状态。",(int)refresh.StatusCode);
        using var verified=await client.GetAsync($"Series/AniDB/{animeId}",ct);
        if(!verified.IsSuccessStatusCode)throw new ShokoApiException("AniDB 元数据尚未就绪，可能正在排队或下载受限；请稍后重试预览。身份未锁定。",(int)verified.StatusCode);
    }

    public async Task EnsureTmdbShowAsync(int tmdbShowId, CancellationToken ct)
    {
        if (tmdbShowId <= 0) throw new ArgumentOutOfRangeException(nameof(tmdbShowId));
        using var local = await client.GetAsync($"Tmdb/Show/{tmdbShowId}", ct);
        if (local.IsSuccessStatusCode) return;
        if (local.StatusCode != HttpStatusCode.NotFound) throw new ShokoApiException("tmdb_local_lookup_failed", (int)local.StatusCode);
        // Online search only returns a candidate. Persist its metadata via the
        // existing admin API and await completion before locking the identity.
        using var refresh = await client.PostAsJsonAsync($"Tmdb/Show/{tmdbShowId}/Action/Refresh",
            new { Immediate = true, QuickRefresh = true, Force = false, DownloadImages = false, DownloadCrewAndCast = false, DownloadAlternateOrdering = false }, ct);
        if (!refresh.IsSuccessStatusCode) throw new ShokoApiException("tmdb_metadata_download_failed", (int)refresh.StatusCode);
        using var verified = await client.GetAsync($"Tmdb/Show/{tmdbShowId}", ct);
        if (!verified.IsSuccessStatusCode) throw new ShokoApiException("tmdb_metadata_not_available", (int)verified.StatusCode);
    }

    public async Task<JsonElement> ConfirmAniDbAsync(int folderId, int animeId, int? secondaryTmdbId, CancellationToken ct)
    {
        if (folderId <= 0 || animeId <= 0 || secondaryTmdbId is <= 0) throw new ArgumentOutOfRangeException(nameof(folderId));
        if (secondaryTmdbId.HasValue) await EnsureTmdbShowAsync(secondaryTmdbId.Value, ct);
        using var response = await client.PostAsJsonAsync($"ImportFolder/{folderId}/Identity/AniDB", new { AniDBAnimeID = animeId, TmdbShowID = secondaryTmdbId ?? 0 }, ct);
        if (!response.IsSuccessStatusCode) throw new ShokoApiException(IdentityFailure(await response.Content.ReadAsStringAsync(ct)), (int)response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }
    internal static string IdentityFailure(string response)
    {
        var text=response.ToLowerInvariant();
        if(text.Contains("already confirmed"))return "目录身份已锁定；请刷新查看已有身份，修改前需要显式重置。";
        if(text.Contains("already belongs"))return "该 AniDB 作品已属于现有系列，不能重复建立身份。";
        if(text.Contains("not in the local database"))return "该作品的元数据尚未下载到当前 Shoko；搜索结果不代表元数据已入库。";
        if(text.Contains("no episodes"))return "来源中没有可配对的分集，请先检查元数据下载。";
        if(text.Contains("banned"))return "当前服务报告 AniDB 请求受限；请查看 AniDB 状态。";
        return "主身份确认被服务拒绝；请检查目录身份、元数据是否已入库及管理员权限。此错误不等同于 AniDB 限制。";
    }
    public void Dispose() => client.Dispose();
}
