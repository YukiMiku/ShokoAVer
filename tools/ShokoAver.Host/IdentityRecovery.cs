using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;
using Shoko.Server.Repositories;

namespace ShokoAver.Host;

internal sealed record SavedIdentity(string Path,int Source,int Provider,int? Auxiliary,int[] AnimeIds);
internal static class IdentityRecovery
{
    private static string FileFor(int folderId)=>System.IO.Path.Combine(Environment.GetEnvironmentVariable("SHOKO_HOME")!,"identity-recovery",folderId+".json");
    public static SavedIdentity? Read(int folderId)
    {
        try{return JsonSerializer.Deserialize<SavedIdentity>(File.ReadAllText(FileFor(folderId)));}
        catch(Exception e)when(e is IOException or JsonException){return null;}
    }
    public static void Capture(int seriesId)
    {
        var series=RepoFactory.AnimeSeries.GetByID(seriesId);if(series is null)return;
        foreach(var folder in RepoFactory.ImportFolder.GetAll().Where(f=>f.IdentityState==2&&f.IdentitySeriesID==seriesId))
        {
            var ids=series.IdentitySource==0?[series.AniDB_ID]:series.AllAnimeEpisodes.OrderBy(e=>e.SourceEpisodeNumber).Select(e=>e.AniDB_Episode?.AnimeID??0).Where(id=>id>0).Distinct().ToArray();
            var record=new SavedIdentity(folder.ImportFolderLocation,folder.IdentitySource,folder.IdentityProviderID,series.IdentitySource==0?series.TmdbShowID:null,ids);
            var file=FileFor(folder.ImportFolderID);Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);var temp=file+".tmp";File.WriteAllText(temp,JsonSerializer.Serialize(record));File.Move(temp,file,true);
        }
    }
}
public sealed partial class IdentityRecoveryFilter:IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context,ActionExecutionDelegate next)
    {
        var match=SeriesDelete().Match(context.HttpContext.Request.Path.Value??"");
        if(HttpMethods.IsDelete(context.HttpContext.Request.Method)&&match.Success)IdentityRecovery.Capture(int.Parse(match.Groups[1].Value));
        await next();
    }
    [GeneratedRegex(@"^/api/v3(?:\.0)?/Series/(\d+)/?$",RegexOptions.IgnoreCase)]private static partial Regex SeriesDelete();
}
