using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shoko.Server.Repositories;
using Shoko.Server.Services;
using Shoko.Server.Settings;

namespace ShokoAver.Host;

// Reuses D's identity service; neither scans at startup nor changes the chosen identity.
[ApiController, ApiVersionNeutral, Authorize("admin")]
[Route("/api/local/folders/{id:int}/scan")]
public sealed class FolderScanController(ImportFolderIdentityService identities,ActionService actions,ISettingsProvider settings):ControllerBase
{
    private static readonly SemaphoreSlim Gate=new(1);
    [HttpPost]
    public async Task<IActionResult> Scan(int id,CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            var folder=RepoFactory.ImportFolder.GetByID(id);if(folder is null)return NotFound();
            if(folder.IdentityState==1)return BadRequest("请先确认目录身份。");
            var renamer=settings.GetSettings().Plugins.Renamer;
            if(renamer.MoveOnImport||renamer.RelocateOnImport||renamer.RenameOnImport)return BadRequest("请先关闭自动移动和改名。");
            if(!Directory.Exists(folder.ImportFolderLocation))return BadRequest("媒体目录不可访问，请检查磁盘连接。");
            var restored=false;
            if(folder.IdentityState==2&&folder.IdentitySeriesID is {} oldId&&RepoFactory.AnimeSeries.GetByID(oldId) is null)
            {
                // Do not recreate an empty/offline directory's work merely because a scan was requested.
                if(!folder.Files.Any(Shoko.Server.Utilities.Utils.IsVideo))return Ok(new{Restored=false,Empty=true});
                var source=folder.IdentitySource;var provider=folder.IdentityProviderID;
                var animeIds=Array.Empty<int>();var auxiliary=0;
                var saved=IdentityRecovery.Read(id);if(saved is not null&&(saved.Source!=source||saved.Provider!=provider||!string.Equals(saved.Path,folder.ImportFolderLocation,StringComparison.OrdinalIgnoreCase)))saved=null;
                if(source==0)
                {
                    if(RepoFactory.AniDB_Anime.GetByAnimeID(provider) is null)return Conflict("已锁定的 AniDB 资料缺失，请重新下载资料后扫描。");
                    var links=RepoFactory.CrossRef_AniDB_TMDB_Show.GetByAnidbAnimeID(provider).Select(x=>x.TmdbShowID).Distinct().ToArray();
                    if(saved?.Auxiliary is >0&&RepoFactory.TMDB_Show.GetByTmdbShowID(saved.Auxiliary.Value) is not null)auxiliary=saved.Auxiliary.Value;
                    else if(links.Length==1&&RepoFactory.TMDB_Show.GetByTmdbShowID(links[0]) is not null)auxiliary=links[0];
                }
                else
                {
                    var links=RepoFactory.CrossRef_AniDB_TMDB_Episode.GetByTmdbShowID(provider).Where(x=>x.TmdbEpisode is {SeasonNumber:>0}).OrderBy(x=>x.TmdbEpisode!.SeasonNumber).ThenBy(x=>x.TmdbEpisode!.EpisodeNumber).ToArray();
                    animeIds=saved?.AnimeIds??links.Select(x=>x.AnidbAnimeID).Distinct().ToArray();
                    if(animeIds.Length==0)return Conflict("TMDB 主身份的原分集对应缺失，请重新预览身份。");
                    var preview=identities.GetPreview(provider,animeIds);
                    if(preview.Rows.Count==0||preview.Rows.Any(p=>!links.Any(l=>l.AnidbEpisodeID==p.AniDBEpisodeID&&l.TmdbEpisodeID==p.TmdbEpisodeID)))return Conflict("原分集对应与拍平顺序不一致，请重新预览身份；未修改现有资料。");
                    if(animeIds.Any(a=>RepoFactory.AnimeSeries.GetByAnimeID(a) is not null))return Conflict("AniDB 已属于其他系列，不能自动接管；请重新预览身份。");
                }
                // Confirm is the same D service used by the identity wizard. Only unlock
                // this in-memory orphan long enough to recreate the exact existing identity.
                folder.IdentityState=0;
                try
                {
                    if(source==0)await identities.ConfirmAniDB(id,provider,auxiliary);
                    else identities.Confirm(id,provider,animeIds);
                    restored=true;
                }
                catch{folder.IdentityState=2;folder.IdentitySource=source;folder.IdentityProviderID=provider;folder.IdentitySeriesID=oldId;RepoFactory.ImportFolder.SaveImportFolder(folder);throw;}
            }
            ct.ThrowIfCancellationRequested();
            await actions.RunImport_ScanFolder(id,skipMyList:true);
            return Ok(new{Restored=restored,Submitted=true});
        }
        finally{Gate.Release();}
    }
}
