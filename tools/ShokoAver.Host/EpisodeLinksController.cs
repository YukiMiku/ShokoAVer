using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shoko.Server.Repositories;
using Shoko.Server.Providers.TMDB;
namespace ShokoAver.Host;
[ApiController,ApiVersionNeutral,Authorize("admin"),Route("api/local/series/{id:int}/episode-links")]
public sealed class EpisodeLinksController(TmdbLinkingService linking):ControllerBase
{
    public sealed record Link(int AniDBID,int TmdbID);
    public sealed record LinkRequest(Link[] Mapping);
    private static readonly SemaphoreSlim Gate=new(1,1);
    // Flattened TMDB identities may contain several AniDB anime. The core
    // series cross-reference getter only queries the first anime identity.
    [HttpGet]
    public ActionResult Read(int id)
    {
        var series=RepoFactory.AnimeSeries.GetByID(id);if(series is null)return NotFound();
        if(series.IdentitySource!=1)return BadRequest("此接口用于 TMDB 主身份。");
        return Ok(RepoFactory.AnimeEpisode.GetBySeriesID(id).Select(ep=>new {
            AnidbAnimeID=ep.AniDB_Episode?.AnimeID??0,
            AnidbEpisodeID=ep.AniDB_EpisodeID,
            TmdbShowID=series.TmdbShowID??0,
            TmdbEpisodeID=ep.TmdbEpisodeID??0
        }).ToArray());
    }
    [HttpPost]
    public async Task<ActionResult> Save(int id,LinkRequest body,CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try{
            var series=RepoFactory.AnimeSeries.GetByID(id);if(series is null)return NotFound();
            if(series.IdentitySource!=1||series.TmdbShowID is not >0)return BadRequest("此接口用于 TMDB 主身份。");
            var episodes=RepoFactory.AnimeEpisode.GetBySeriesID(id).ToArray();
            var targets=RepoFactory.TMDB_Episode.GetByTmdbShowID(series.TmdbShowID.Value).Where(e=>e.SeasonNumber>0).OrderBy(e=>e.SeasonNumber).ThenBy(e=>e.EpisodeNumber).Select((e,i)=>(e.TmdbEpisodeID,Number:i+1)).ToDictionary(e=>e.TmdbEpisodeID,e=>e.Number);
            if(body.Mapping is null||body.Mapping.Select(x=>x.AniDBID).Distinct().Count()!=body.Mapping.Length)return BadRequest("重复或空的分集修改。");
            foreach(var link in body.Mapping)if(!episodes.Any(e=>e.AniDB_EpisodeID==link.AniDBID)||link.TmdbID<0||(link.TmdbID>0&&!targets.ContainsKey(link.TmdbID)))return BadRequest("分集不属于当前身份；未保存。");
            var changes=body.Mapping.ToDictionary(x=>x.AniDBID,x=>x.TmdbID);
            var final=episodes.Select(e=>changes.GetValueOrDefault(e.AniDB_EpisodeID,e.TmdbEpisodeID??0)).Where(x=>x>0).ToArray();
            if(final.Distinct().Count()!=final.Length)return Conflict("一个 TMDB 分集不能在拍平主身份中重复使用，请先解除旧对应。");
            // Keep the D-created series, file associations and primary source. Only
            // synchronize its explicit per-episode source fields with manual links.
            foreach(var link in body.Mapping){var ep=episodes.Single(e=>e.AniDB_EpisodeID==link.AniDBID);linking.SetEpisodeLink(link.AniDBID,link.TmdbID,false,null);ep.TmdbEpisodeID=link.TmdbID>0?link.TmdbID:null;if(link.TmdbID>0)ep.SourceEpisodeNumber=targets[link.TmdbID];RepoFactory.AnimeEpisode.Save(ep);}
            return Ok(new{Saved=body.Mapping.Length});
        }finally{Gate.Release();}
    }
}
