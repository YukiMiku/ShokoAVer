using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shoko.Server.Repositories;

namespace ShokoAver.Host;

// Extends the copied D API at its serialization boundary. It neither changes
// identity decisions nor writes new database columns or tables.
public sealed partial class LocalMetadataFilter(IOptions<MvcNewtonsoftJsonOptions> options,Shoko.Server.Providers.TMDB.TmdbMetadataService metadata):IAsyncResultFilter
{
    public async Task OnResultExecutionAsync(ResultExecutingContext context,ResultExecutionDelegate next)
    {
        var path=context.HttpContext.Request.Path.Value??"";
        if(HttpMethods.IsGet(context.HttpContext.Request.Method)&&context.Result is ObjectResult {Value:not null} result && (result.StatusCode ?? 200) < 300){
            var series=SeriesRoute().IsMatch(path);var episode=EpisodeRoute().IsMatch(path);var image=ImageRoute().Match(path);
            if(series||episode||image.Success){
                var json=JToken.FromObject(result.Value,JsonSerializer.Create(options.Value.SerializerSettings));
                IEnumerable<JObject> Rows()=>json is JArray array?array.OfType<JObject>():json is JObject obj?(obj["List"] is JArray list?list.OfType<JObject>():[obj]):[];
                var translated=new Dictionary<int,string>();
                if(episode){
                    using var gate=new SemaphoreSlim(3);
                    var candidates=Rows().Select(r=>(int?)r["IDs"]?["ID"]??0).Where(id=>id>0).Distinct();
                    await Task.WhenAll(candidates.Select(async id=>{
                        var ep=RepoFactory.AnimeEpisode.GetByID(id);
                        if(ep is null||Shoko.Server.Services.MetadataSourcePreference.Get(ep.SourcePreferences,"description") is not null||!string.IsNullOrEmpty(Shoko.Server.Services.MetadataSourcePreference.GetCustom(ep.SourcePreferences,"description")))return;
                        await gate.WaitAsync(context.HttpContext.RequestAborted);
                        try{
                            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(context.HttpContext.RequestAborted);deadline.CancelAfter(TimeSpan.FromSeconds(15));
                            var response=await new MetadataTranslationsController(metadata).Read("Episode",id,deadline.Token);
                            if(response is OkObjectResult { Value:MetadataTranslationsController.Candidate[] values }){
                                var description=values.Where(v=>v.Field=="description"&&(v.Language.StartsWith("ja")||v.Language.StartsWith("en"))).OrderBy(v=>v.Language.StartsWith("ja")?0:1).Select(v=>v.Value).FirstOrDefault()??"";
                                lock(translated)translated[id]=description;
                            }
                        }catch(Exception)when(!context.HttpContext.RequestAborted.IsCancellationRequested){}finally{gate.Release();}
                    }));
                }
                foreach(var row in Rows()){
                    var id=(int?)row["IDs"]?["ID"]??0;
                    if(series&&id>0){var model=RepoFactory.AnimeSeries.GetByID(id);if(model is not null){var tmdb=model.IdentitySource==1&&model.TmdbShowID is >0;row["IdentitySource"]=tmdb?1:0;row["IdentityProviderID"]=tmdb?model.TmdbShowID!.Value:model.AniDB_ID;}}
                    if(episode&&id>0){
                        var ep=RepoFactory.AnimeEpisode.GetByID(id);
                        if(ep is not null&&string.IsNullOrEmpty(ep.EpisodeNameOverride)&&Shoko.Server.Services.MetadataSourcePreference.Get(ep.SourcePreferences,"title") is null){
                            var jp=RepoFactory.AniDB_Episode_Title.GetByEpisodeID(ep.AniDB_EpisodeID).FirstOrDefault(t=>t.Language.ToString()=="Japanese")?.Title;
                            if(!string.IsNullOrWhiteSpace(jp))row["Name"]=jp;
                        }
                        if(ep is not null&&Shoko.Server.Services.MetadataSourcePreference.Get(ep.SourcePreferences,"description") is null&&string.IsNullOrEmpty(Shoko.Server.Services.MetadataSourcePreference.GetCustom(ep.SourcePreferences,"description"))){
                            var overviews=ep.TmdbEpisodes.SelectMany(e=>e.GetAllOverviews()).Concat(ep.TmdbMovies.SelectMany(m=>m.GetAllOverviews()));
                            row["Description"]=translated.TryGetValue(id,out var fetched)?fetched:overviews.Where(o=>o.LanguageCode is "ja" or "en"&&!string.IsNullOrWhiteSpace(o.Value)).OrderBy(o=>o.LanguageCode=="ja"?0:1).Select(o=>o.Value).FirstOrDefault()??"";
                        }
                        if(row["Images"] is JObject images)AddCustom(images,id);
                    }
                }
                if(image.Success&&json is JObject imageObject)AddCustom(imageObject,int.Parse(image.Groups[1].Value));
                result.Value=json;
            }
        }
        await next();
        if(context.HttpContext.Response.StatusCode<300&&HttpMethods.IsDelete(context.HttpContext.Request.Method)&&(path.Contains("/Series/")||path.Contains("/Episode/")||path.Contains("/Identity")))CustomImagesController.CleanupOrphans();
    }
    private static void AddCustom(JObject images,int id){var file=CustomImagesController.Existing(id);if(file is null)return;var thumbnails=images["Thumbnails"] as JArray??new JArray();foreach(var existing in thumbnails.OfType<JObject>())existing["Preferred"]=false;thumbnails.Insert(0,new JObject{["ID"]=id,["Source"]="Shoko",["Type"]="Thumbnail",["Preferred"]=true,["Disabled"]=false,["RelativeFilepath"]="Shoko/episodes/"+Path.GetFileName(file)});images["Thumbnails"]=thumbnails;}
    [GeneratedRegex(@"^/api/v3(?:\.0)?/Series(?:/\d+)?/?$",RegexOptions.IgnoreCase)]private static partial Regex SeriesRoute();
    [GeneratedRegex(@"^/api/v3(?:\.0)?/(?:Series/\d+/)?Episode(?:/\d+)?/?$",RegexOptions.IgnoreCase)]private static partial Regex EpisodeRoute();
    [GeneratedRegex(@"^/api/v3(?:\.0)?/Episode/(\d+)/Images/?$",RegexOptions.IgnoreCase)]private static partial Regex ImageRoute();
}
