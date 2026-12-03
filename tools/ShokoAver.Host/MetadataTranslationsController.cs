using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shoko.Server.Repositories;
using Shoko.Server.Providers.TMDB;
using TMDbLib.Objects.General;
using TMDbLib.Objects.TvShows;
using TMDbLib.Objects.Movies;
namespace ShokoAver.Host;

[ApiController,ApiVersionNeutral,Authorize("admin"),Route("api/local/metadata/{kind}/{id:int}/translations")]
public sealed class MetadataTranslationsController(TmdbMetadataService metadata):ControllerBase
{
    public sealed record Candidate(string Field,int Source,string Language,string Value);
    private static readonly ConcurrentDictionary<string,(DateTime Expires,Candidate[] Rows)> Cache=new();
    [HttpGet]
    public async Task<ActionResult> Read(string kind,int id,CancellationToken ct)
    {
        if(kind is not ("Series" or "Episode"))return BadRequest();
        var key=$"{kind}/{id}";
        if(Cache.TryGetValue(key,out var cached)&&cached.Expires>DateTime.UtcNow)return Ok(cached.Rows);
        var cacheRoot=Path.Combine(Environment.GetEnvironmentVariable("SHOKO_HOME")??AppContext.BaseDirectory,"metadata-language-cache");
        var cacheFile=Path.Combine(cacheRoot,$"{kind}-{id}.json");
        if(System.IO.File.Exists(cacheFile)&&System.IO.File.GetLastWriteTimeUtc(cacheFile)>DateTime.UtcNow.AddDays(-1)){
            try{var stored=System.Text.Json.JsonSerializer.Deserialize<Candidate[]>(await System.IO.File.ReadAllTextAsync(cacheFile,ct));if(stored is not null){Cache[key]=(DateTime.UtcNow.AddMinutes(10),stored);return Ok(stored);}}catch(System.Text.Json.JsonException){}
        }
        var rows=new List<Candidate>();
        void Add(TranslationsContainer? translations){foreach(var t in translations?.Translations??[]){
            if(t.Iso_639_1 is not ("zh" or "en" or "ja"))continue;
            var lang=t.Iso_639_1+(string.IsNullOrEmpty(t.Iso_3166_1)?"":"-"+t.Iso_3166_1);
            if(!string.IsNullOrWhiteSpace(t.Data?.Name))rows.Add(new("title",1,lang,t.Data.Name));
            if(!string.IsNullOrWhiteSpace(t.Data?.Overview))rows.Add(new("description",1,lang,t.Data.Overview));
        }}
        if(kind=="Series"){
            var series=RepoFactory.AnimeSeries.GetByID(id);if(series is null)return NotFound();
            var ids=series.TmdbShows.Select(s=>s.TmdbShowID).Concat(series.TmdbShowID is >0?[series.TmdbShowID.Value]:[]).Distinct();
            foreach(var showId in ids){ct.ThrowIfCancellationRequested();var show=await metadata.UseClient(c=>c.GetTvShowAsync(showId,TvShowMethods.Translations,"en-US"),"Read multilingual show metadata").WaitAsync(ct);Add(show?.Translations);}
        }else{
            var episode=RepoFactory.AnimeEpisode.GetByID(id);if(episode is null)return NotFound();
            var eps=episode.TmdbEpisodes.ToList();
            if(episode.TmdbEpisodeID is >0&&RepoFactory.TMDB_Episode.GetByTmdbEpisodeID(episode.TmdbEpisodeID.Value) is {} direct&&!eps.Any(e=>e.TmdbEpisodeID==direct.TmdbEpisodeID))eps.Add(direct);
            foreach(var ep in eps){ct.ThrowIfCancellationRequested();var value=await metadata.UseClient(c=>c.GetTvEpisodeAsync(ep.TmdbShowID,ep.SeasonNumber,ep.EpisodeNumber,TvEpisodeMethods.Translations),"Read multilingual episode metadata").WaitAsync(ct);Add(value?.Translations);}
            foreach(var movie in episode.TmdbMovies){ct.ThrowIfCancellationRequested();var value=await metadata.UseClient(c=>c.GetMovieAsync(movie.TmdbMovieID,"en-US",null,MovieMethods.Translations),"Read multilingual movie metadata").WaitAsync(ct);Add(value?.Translations);}
        }
        var result=rows.Distinct().ToArray();Cache[key]=(DateTime.UtcNow.AddMinutes(10),result);
        Directory.CreateDirectory(cacheRoot);var temp=cacheFile+"."+Guid.NewGuid().ToString("N")+".tmp";
        await System.IO.File.WriteAllTextAsync(temp,System.Text.Json.JsonSerializer.Serialize(result),ct);System.IO.File.Move(temp,cacheFile,true);
        return Ok(result);
    }
}
