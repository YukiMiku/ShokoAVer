using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Shoko.Models.Enums;
using Shoko.Server.Extensions;
using Shoko.Server.Models;
using Shoko.Server.Models.CrossReference;
using Shoko.Server.Repositories;
using Shoko.Server.Tasks;

namespace Shoko.Server.Services;

/// <summary>
/// Establishes the identity of a managed folder by hand, and builds the Shoko
/// series for it from either an AniDB anime or a TMDB show.
/// </summary>
/// <remarks>
/// A folder is one work. When the identity is a TMDB show, the whole show is
/// numbered as one flat season, and every episode is linked back to the AniDB
/// episode it was mapped onto, so files keep being recognised by their AniDB
/// hash and the AniDB data stays available for titles and file names.
/// </remarks>
public class ImportFolderIdentityService
{
    private readonly AnimeGroupCreator _groupCreator;
    private readonly AnimeSeriesService _seriesService;

    public ImportFolderIdentityService(AnimeGroupCreator groupCreator, AnimeSeriesService seriesService)
    {
        _groupCreator = groupCreator;
        _seriesService = seriesService;
    }

    public sealed record PreviewRow(
        int AbsoluteNumber,
        int SeasonNumber,
        int EpisodeNumber,
        int TmdbEpisodeID,
        int AniDBAnimeID,
        int AniDBEpisodeID,
        int AniDBEpisodeNumber);

    public sealed record Preview(
        int TmdbShowID,
        string ShowTitle,
        int TmdbEpisodeCount,
        int AniDBEpisodeCount,
        IReadOnlyList<PreviewRow> Rows);

    /// <summary>
    /// Maps the selected AniDB anime, in order, onto the episodes of the TMDB
    /// show, skipping specials on both sides.
    /// </summary>
    public Preview GetPreview(int tmdbShowId, IReadOnlyList<int> anidbAnimeIds)
    {
        if (tmdbShowId <= 0)
            throw new ArgumentException("A TMDB show id is required.", nameof(tmdbShowId));
        if (anidbAnimeIds is null || anidbAnimeIds.Count == 0)
            throw new ArgumentException("At least one AniDB anime is required.", nameof(anidbAnimeIds));

        var show = RepoFactory.TMDB_Show.GetByTmdbShowID(tmdbShowId)
            ?? throw new InvalidOperationException($"The TMDB show {tmdbShowId} is not in the local database yet. Refresh it first.");

        var tmdbEpisodes = RepoFactory.TMDB_Episode.GetByTmdbShowID(tmdbShowId)
            .Where(episode => episode.SeasonNumber > 0)
            .OrderBy(episode => episode.SeasonNumber)
            .ThenBy(episode => episode.EpisodeNumber)
            .ToList();

        var anidbEpisodes = anidbAnimeIds
            .SelectMany(animeId => RepoFactory.AniDB_Episode.GetByAnimeID(animeId)
                .Where(episode => (EpisodeType)episode.EpisodeType == EpisodeType.Episode)
                .OrderBy(episode => episode.EpisodeNumber)
                .Select(episode => (AnimeID: animeId, Episode: episode)))
            .ToList();

        var count = Math.Min(tmdbEpisodes.Count, anidbEpisodes.Count);
        var rows = new List<PreviewRow>(count);
        for (var i = 0; i < count; i++)
        {
            var tmdb = tmdbEpisodes[i];
            var anidb = anidbEpisodes[i];
            rows.Add(new PreviewRow(i + 1, tmdb.SeasonNumber, tmdb.EpisodeNumber, tmdb.TmdbEpisodeID, anidb.AnimeID, anidb.Episode.EpisodeID, anidb.Episode.EpisodeNumber));
        }

        return new Preview(tmdbShowId, show.EnglishTitle, tmdbEpisodes.Count, anidbEpisodes.Count, rows);
    }

    /// <summary>
    /// Locks the identity of the folder and creates its series and episodes.
    /// </summary>
    /// <remarks>
    /// The identity can only be set once. Every selected anime must be free of
    /// an existing Shoko series, otherwise the identity would steal a work that
    /// is already in the library.
    /// </remarks>
    public SVR_AnimeSeries Confirm(int importFolderId, int tmdbShowId, IReadOnlyList<int> anidbAnimeIds, bool takeOver = false)
    {
        var folder = RepoFactory.ImportFolder.GetByID(importFolderId)
            ?? throw new InvalidOperationException($"The import folder {importFolderId} does not exist.");

        if (folder.IdentityState == Shoko.Models.Server.ImportFolder.IdentityStateConfirmed)
            throw new InvalidOperationException("The identity of this folder is already confirmed and cannot be changed.");

        var preview = GetPreview(tmdbShowId, anidbAnimeIds);
        if (preview.Rows.Count == 0)
            throw new InvalidOperationException("The TMDB show and the AniDB anime have no episodes to pair up.");

        foreach (var animeId in anidbAnimeIds)
        {
            if (RepoFactory.AniDB_Anime.GetByAnimeID(animeId) is null)
                throw new InvalidOperationException($"The AniDB anime {animeId} is not in the local database yet.");
        }

        // An existing series for any of the anime blocks the conversion, because
        // its episodes would collide with the ones created here. Taking over
        // removes those series first; their files stay on disk and are picked up
        // again by the scan through the AniDB cross references.
        var existingSeries = anidbAnimeIds
            .Select(RepoFactory.AnimeSeries.GetByAnimeID)
            .WhereNotNull()
            .ToList();
        if (existingSeries.Count > 0 && !takeOver)
            throw new InvalidOperationException(
                $"这些 AniDB 番剧已经有剧集（{string.Join(", ", anidbAnimeIds.Where(id => RepoFactory.AnimeSeries.GetByAnimeID(id) is not null))}），确认接管会删除旧剧集后重建。");

        foreach (var oldSeries in existingSeries)
        {
            foreach (var episode in RepoFactory.AnimeEpisode.GetBySeriesID(oldSeries.AnimeSeriesID).ToList())
                RepoFactory.AnimeEpisode.Delete(episode);
            RepoFactory.AnimeSeries.Delete(oldSeries);
        }

        var now = DateTime.Now;
        var series = new SVR_AnimeSeries
        {
            AniDB_ID = anidbAnimeIds[0],
            IdentitySource = Shoko.Models.Server.AnimeSeries.IdentitySourceTmdb,
            TmdbShowID = tmdbShowId,
            LatestLocalEpisodeNumber = 0,
            DateTimeCreated = now,
            DateTimeUpdated = now,
            UpdatedAt = now,
            SeriesNameOverride = string.Empty,
        };

        var group = _groupCreator.GetOrCreateSingleGroupForSeries(series);
        series.AnimeGroupID = group.AnimeGroupID;
        RepoFactory.AnimeSeries.Save(series, false, false);

        foreach (var row in preview.Rows)
        {
            var episode = new SVR_AnimeEpisode
            {
                AnimeSeriesID = series.AnimeSeriesID,
                AniDB_EpisodeID = row.AniDBEpisodeID,
                TmdbEpisodeID = row.TmdbEpisodeID,
                SourceEpisodeNumber = row.AbsoluteNumber,
                DateTimeCreated = now,
                DateTimeUpdated = now,
            };
            RepoFactory.AnimeEpisode.Save(episode);

            if (RepoFactory.CrossRef_AniDB_TMDB_Episode.GetByAnidbEpisodeAndTmdbEpisodeIDs(row.AniDBEpisodeID, row.TmdbEpisodeID) is null)
                RepoFactory.CrossRef_AniDB_TMDB_Episode.Save(new CrossRef_AniDB_TMDB_Episode(row.AniDBEpisodeID, row.AniDBAnimeID, row.TmdbEpisodeID, tmdbShowId));

            if (RepoFactory.CrossRef_AniDB_TMDB_Show.GetByAnidbAnimeAndTmdbShowIDs(row.AniDBAnimeID, tmdbShowId) is null)
                RepoFactory.CrossRef_AniDB_TMDB_Show.Save(new CrossRef_AniDB_TMDB_Show(row.AniDBAnimeID, tmdbShowId));
        }

        folder.IdentityState = Shoko.Models.Server.ImportFolder.IdentityStateConfirmed;
        folder.IdentitySource = Shoko.Models.Server.ImportFolder.IdentitySourceTmdb;
        folder.IdentityProviderID = tmdbShowId;
        folder.IdentitySeriesID = series.AnimeSeriesID;
        RepoFactory.ImportFolder.SaveImportFolder(folder);

        RepoFactory.AnimeSeries.Save(series, true, false);

        return series;
    }

    /// <summary>
    /// Locks the identity of a folder to an AniDB anime and builds its series.
    /// </summary>
    /// <remarks>
    /// This is the historical behaviour, only with the anime picked by hand
    /// instead of guessed while scanning. The episodes come from the anime.
    /// </remarks>
    public async Task<SVR_AnimeSeries> ConfirmAniDB(int importFolderId, int anidbAnimeId, int tmdbShowId = 0)
    {
        var folder = RepoFactory.ImportFolder.GetByID(importFolderId)
            ?? throw new InvalidOperationException($"The import folder {importFolderId} does not exist.");

        if (folder.IdentityState == Shoko.Models.Server.ImportFolder.IdentityStateConfirmed)
            throw new InvalidOperationException("The identity of this folder is already confirmed and cannot be changed.");

        var anime = RepoFactory.AniDB_Anime.GetByAnimeID(anidbAnimeId)
            ?? throw new InvalidOperationException($"The AniDB anime {anidbAnimeId} is not in the local database yet.");

        if (tmdbShowId > 0 && RepoFactory.TMDB_Show.GetByTmdbShowID(tmdbShowId) is null)
            throw new InvalidOperationException($"The TMDB show {tmdbShowId} is not in the local database yet. Refresh it first.");

        var now = DateTime.Now;
        var series = RepoFactory.AnimeSeries.GetByAnimeID(anidbAnimeId);
        if (series is not null)
        {
            // The anime was already imported under the old behaviour; keep that
            // series, its episodes and its watch state, and just pin the identity.
            series.IdentitySource = Shoko.Models.Server.AnimeSeries.IdentitySourceAniDB;
            if (tmdbShowId > 0) series.TmdbShowID = tmdbShowId;
            RepoFactory.AnimeSeries.Save(series, false, false);
        }
        else
        {
            series = new SVR_AnimeSeries
            {
                AniDB_ID = anidbAnimeId,
                IdentitySource = Shoko.Models.Server.AnimeSeries.IdentitySourceAniDB,
                TmdbShowID = tmdbShowId > 0 ? tmdbShowId : null,
                LatestLocalEpisodeNumber = 0,
                DateTimeCreated = now,
                DateTimeUpdated = now,
                UpdatedAt = now,
                SeriesNameOverride = string.Empty,
            };

            var group = _groupCreator.GetOrCreateSingleGroupForSeries(series);
            series.AnimeGroupID = group.AnimeGroupID;
            RepoFactory.AnimeSeries.Save(series, false, false);

            await _seriesService.CreateAnimeEpisodes(series);
        }

        folder.IdentityState = Shoko.Models.Server.ImportFolder.IdentityStateConfirmed;
        folder.IdentitySource = Shoko.Models.Server.ImportFolder.IdentitySourceAniDB;
        folder.IdentityProviderID = anidbAnimeId;
        folder.IdentitySeriesID = series.AnimeSeriesID;
        RepoFactory.ImportFolder.SaveImportFolder(folder);

        RepoFactory.AnimeSeries.Save(series, true, false);

        return series;
    }

    /// <summary>
    /// Destroys the identity of a folder and everything the identity created.
    /// Files are only detached, never deleted from disk.
    /// </summary>
    public void Reset(int importFolderId)
    {
        var folder = RepoFactory.ImportFolder.GetByID(importFolderId)
            ?? throw new InvalidOperationException($"The import folder {importFolderId} does not exist.");

        if (folder.IdentitySeriesID is { } seriesId && RepoFactory.AnimeSeries.GetByID(seriesId) is { } series)
        {
            foreach (var episode in RepoFactory.AnimeEpisode.GetBySeriesID(series.AnimeSeriesID).ToList())
                RepoFactory.AnimeEpisode.Delete(episode);
            RepoFactory.AnimeSeries.Delete(series);
        }

        folder.IdentityState = Shoko.Models.Server.ImportFolder.IdentityStateLegacy;
        folder.IdentitySource = Shoko.Models.Server.ImportFolder.IdentitySourceAniDB;
        folder.IdentityProviderID = 0;
        folder.IdentitySeriesID = null;
        RepoFactory.ImportFolder.SaveImportFolder(folder);
    }

    /// <summary>
    /// Makes sure every TMDB episode of a TMDB-identified series has a Shoko
    /// episode with the flat number the show uses. Older identities could be
    /// created while part of the AniDB data was missing, which left holes in the
    /// episode list (e.g. 1-30 followed by 55-79) and made manual matching fail.
    /// </summary>
    /// <returns>The number of episodes created or renumbered.</returns>
    public int RepairIdentitySeries()
    {
        var repaired = 0;
        foreach (var series in RepoFactory.AnimeSeries.GetAll()
                     .Where(candidate => candidate.IdentitySource == Shoko.Models.Server.AnimeSeries.IdentitySourceTmdb
                         && candidate.TmdbShowID is > 0))
        {
            var showId = series.TmdbShowID!.Value;
            var tmdbEpisodes = RepoFactory.TMDB_Episode.GetByTmdbShowID(showId)
                .Where(episode => episode.SeasonNumber > 0)
                .OrderBy(episode => episode.SeasonNumber)
                .ThenBy(episode => episode.EpisodeNumber)
                .ToList();
            if (tmdbEpisodes.Count == 0) continue;

            // Flat numbering across seasons, e.g. S2E1 right after S1E54.
            var flatByTmdbEpisode = new Dictionary<int, int>();
            var offset = 0;
            foreach (var season in tmdbEpisodes.GroupBy(episode => episode.SeasonNumber).OrderBy(group => group.Key))
            {
                foreach (var episode in season)
                    flatByTmdbEpisode[episode.TmdbEpisodeID] = offset + episode.EpisodeNumber;
                offset += season.Count();
            }

            var existing = RepoFactory.AnimeEpisode.GetBySeriesID(series.AnimeSeriesID)
                .Where(episode => episode.TmdbEpisodeID is > 0)
                .GroupBy(episode => episode.TmdbEpisodeID!.Value)
                .ToDictionary(group => group.Key, group => group.First());

            foreach (var (tmdbEpisodeId, flatNumber) in flatByTmdbEpisode)
            {
                if (existing.TryGetValue(tmdbEpisodeId, out var episode))
                {
                    if (episode.SourceEpisodeNumber == flatNumber) continue;
                    episode.SourceEpisodeNumber = flatNumber;
                    RepoFactory.AnimeEpisode.Save(episode);
                    repaired++;
                    continue;
                }

                var xref = RepoFactory.CrossRef_AniDB_TMDB_Episode.GetByTmdbEpisodeID(tmdbEpisodeId).FirstOrDefault();
                if (xref is null) continue;

                var now = DateTime.Now;
                RepoFactory.AnimeEpisode.Save(new SVR_AnimeEpisode
                {
                    AnimeSeriesID = series.AnimeSeriesID,
                    AniDB_EpisodeID = xref.AnidbEpisodeID,
                    TmdbEpisodeID = tmdbEpisodeId,
                    SourceEpisodeNumber = flatNumber,
                    DateTimeCreated = now,
                    DateTimeUpdated = now,
                });
                repaired++;
            }
        }

        return repaired;
    }

    /// <summary>
    /// Tells whether the video lives in a folder whose identity is a TMDB show,
    /// in which case scanning must not create an AniDB series for its anime.
    /// </summary>
    public static bool IsTmdbIdentityVideo(SVR_VideoLocal video)
        => video.Places.Any(place => place.ImportFolder is
        {
            IdentityState: Shoko.Models.Server.ImportFolder.IdentityStateConfirmed,
            IdentitySource: Shoko.Models.Server.ImportFolder.IdentitySourceTmdb,
        });

    /// <summary>
    /// Tells whether the video lives in a folder whose identity is still being
    /// picked, in which case scanning must not run yet.
    /// </summary>
    public static bool IsIdentityPendingVideo(SVR_VideoLocal video)
        => video.Places.Any(place => place.ImportFolder is
        {
            IdentityState: Shoko.Models.Server.ImportFolder.IdentityStatePending,
        });
}


