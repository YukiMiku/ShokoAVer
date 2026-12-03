using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Quartz;
using Shoko.Models.Enums;
using Shoko.Server.Models;
using Shoko.Server.Repositories;
using Shoko.Server.Scheduling.Acquisition.Attributes;
using Shoko.Server.Scheduling.Attributes;
using Shoko.Server.Scheduling.Jobs.AniDB;
using Shoko.Server.Services;
using Shoko.Server.Settings;
using Shoko.Server.Utilities;

namespace Shoko.Server.Scheduling.Jobs.Shoko;

[DatabaseRequired]
[JobKeyGroup(JobKeyGroup.Import)]
public class ManualLinkJob : BaseJob
{
    private readonly IServerSettings _settings;
    private readonly ISchedulerFactory _schedulerFactory;
    private readonly VideoLocal_PlaceService _vlPlaceService;
    private readonly AnimeSeriesService _seriesService;

    private SVR_AnimeEpisode _episode;

    private SVR_VideoLocal _vlocal;

    // The AniDB episode the file should be linked to. When the series follows a
    // TMDB identity its episodes have no AniDB episode of their own, so the
    // matching AniDB episode is resolved through the TMDB episode mapping.
    private int _anidbEpisodeId;

    private int _anidbAnimeId;

    public int VideoLocalID { get; set; }

    public int EpisodeID { get; set; }

    public int Percentage { get; set; }

    public override string TypeName => "Manually Link File to Episode";

    public override string Title => "Manually Linking File to Episode";

    public override Dictionary<string, object> Details => _episode != null && _anidbEpisodeId is not 0 ?
        new()
        {
            { "File Path", Utils.GetDistinctPath(_vlocal.FirstValidPlace?.FullServerPath) },
            { "Anime", RepoFactory.AniDB_Anime.GetByAnimeID(_anidbAnimeId)?.PreferredTitle },
            { "Episode Type", RepoFactory.AniDB_Episode.GetByEpisodeID(_anidbEpisodeId)?.EpisodeType.ToString() ?? "Episode" },
            { "Episode Number", RepoFactory.AniDB_Episode.GetByEpisodeID(_anidbEpisodeId)?.EpisodeNumber ?? 0 }
        } : new()
        {
            { "VideoLocalID", VideoLocalID },
            { "EpisodeID", EpisodeID },
        };

    public override void PostInit()
    {
        _vlocal = RepoFactory.VideoLocal.GetByID(VideoLocalID);
        _episode = RepoFactory.AnimeEpisode.GetByID(EpisodeID);
        if (_vlocal == null) throw new JobExecutionException($"VideoLocal not Found: {VideoLocalID}");
        if (_episode == null) throw new JobExecutionException($"Episode not Found: {EpisodeID}");
        if (_episode.AnimeSeries == null) throw new JobExecutionException($"Series not Found: {_episode.AnimeSeriesID}");

        _anidbEpisodeId = _episode.AniDB_EpisodeID;
        _anidbAnimeId = RepoFactory.AniDB_Episode.GetByEpisodeID(_anidbEpisodeId)?.AnimeID ?? 0;

        if (_anidbEpisodeId is 0 && _episode.TmdbEpisodeID is int tmdbEpisodeId and > 0)
        {
            var mapped = RepoFactory.CrossRef_AniDB_TMDB_Episode.GetByTmdbEpisodeID(tmdbEpisodeId).FirstOrDefault();
            if (mapped is not null)
            {
                _anidbEpisodeId = mapped.AnidbEpisodeID;
                _anidbAnimeId = mapped.AnidbAnimeID;
            }
        }
    }

#pragma warning disable CS0618
    public override async Task Process()
    {
        // The flow has changed.
        // Check for previous existence, merge info if needed
        // If it's a new file or info is missing, queue a hash
        // HashFileJob will create the records for a new file, so don't save an empty record.
        _logger.LogInformation("Processing {Job}: {VideoLocal} | {EpisodeID}", nameof(ManualLinkJob), VideoLocalID, EpisodeID);

        if (_anidbEpisodeId is 0)
            throw new JobExecutionException(
                $"Episode {EpisodeID} has no AniDB episode, so the file cannot be linked to it.");

        var xref = new SVR_CrossRef_File_Episode
        {
            Hash = _vlocal.Hash,
            FileName = _vlocal.FileName,
            FileSize = _vlocal.FileSize,
            CrossRefSource = (int)CrossRefSource.User,
            AnimeID = _anidbAnimeId,
            EpisodeID = _anidbEpisodeId,
            Percentage = Percentage is > 0 and <= 100 ? Percentage : 100,
            EpisodeOrder = 1
        };

        RepoFactory.CrossRef_File_Episode.Save(xref);

        await ProcessFileQualityFilter();

        // Set the import date.
        _vlocal.DateTimeImported = DateTime.Now;
        RepoFactory.VideoLocal.Save(_vlocal);

        var ser = _episode.AnimeSeries;
        ser.EpisodeAddedDate = DateTime.Now;
        RepoFactory.AnimeSeries.Save(ser, false, true);

        //Update will re-save
        await _seriesService.QueueUpdateStats(ser);

        foreach (var grp in ser.AllGroupsAbove)
        {
            grp.EpisodeAddedDate = DateTime.Now;
            RepoFactory.AnimeGroup.Save(grp, false);
        }

        // Dispatch the on file matched event.
        ShokoEventHandler.Instance.OnFileMatched(_vlocal.FirstValidPlace, _vlocal);

        var scheduler = await _schedulerFactory.GetScheduler();
        if (_settings.AniDb.MyList_AddFiles)
            await scheduler.StartJob<AddFileToMyListJob>(job => job.Hash = _vlocal.Hash);

        // Rename and/or move the physical file(s) if needed.
        if (_settings.Plugins.Renamer.RelocateOnImport)
            await scheduler.StartJob<RenameMoveFileJob>(job => job.VideoLocalID = _vlocal.VideoLocalID);
    }
#pragma warning restore CS0618

    private async Task ProcessFileQualityFilter()
    {
        if (!_settings.FileQualityFilterEnabled) return;

        var videoLocals = _episode.VideoLocals.ToList();
        if (videoLocals == null) return;

        videoLocals.Sort(FileQualityFilter.CompareTo);
        var keep = videoLocals.Take(FileQualityFilter.Settings.MaxNumberOfFilesToKeep).ToList();
        foreach (var vl2 in keep) videoLocals.Remove(vl2);

        if (videoLocals.Contains(_vlocal)) videoLocals.Remove(_vlocal);

        videoLocals = videoLocals.Where(FileQualityFilter.CheckFileKeep).ToList();

        foreach (var toDelete in videoLocals.SelectMany(a => a.Places)) await _vlPlaceService.RemoveRecordAndDeletePhysicalFile(toDelete);
    }

    public ManualLinkJob(ISettingsProvider settingsProvider, ISchedulerFactory schedulerFactory, VideoLocal_PlaceService vlPlaceService, AnimeSeriesService seriesService)
    {
        _settings = settingsProvider.GetSettings();
        _schedulerFactory = schedulerFactory;
        _vlPlaceService = vlPlaceService;
        _seriesService = seriesService;
    }

    protected ManualLinkJob() { }
}
