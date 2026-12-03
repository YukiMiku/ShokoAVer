using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shoko.Server.Providers.TMDB;
using Shoko.Server.Repositories;
namespace ShokoAver.Host;
[ApiController,ApiVersionNeutral,Authorize("admin"),Route("api/local/identity/auto")]
public sealed class IdentityAutoController(TmdbLinkingService linking):ControllerBase
{
    [HttpGet]
    public ActionResult Preview([FromQuery]string animeIds,[FromQuery]int showId)
    {
        var parts=animeIds.Split(',');if(parts.Length>30||parts.Any(p=>!int.TryParse(p,out var id)||id<=0))return BadRequest("AniDB ID 无效。");
        var ids=parts.Select(int.Parse).Distinct().ToArray();if(RepoFactory.TMDB_Show.GetByTmdbShowID(showId) is null||ids.Any(id=>RepoFactory.AniDB_Anime.GetByAnimeID(id) is null))return BadRequest("请先下载来源资料并预览。");
        return Ok(ids.SelectMany(id=>linking.MatchAnidbToTmdbEpisodes(id,showId,null,useExisting:true,saveToDatabase:false,useExistingOtherShows:true)).Select(x=>new{ x.AnidbEpisodeID,x.TmdbEpisodeID }).ToArray());
    }
}
