using System;

namespace Shoko.Models.Server
{
    public class AnimeSeries
    {
        /// <summary>The series is identified by an AniDB anime (historical behaviour).</summary>
        public const int IdentitySourceAniDB = 0;

        /// <summary>The series is identified by a TMDB show.</summary>
        public const int IdentitySourceTmdb = 1;

        #region DB Columns

        public int AnimeSeriesID { get; set; }
        public int AnimeGroupID { get; set; }
        public int AniDB_ID { get; set; }
        public DateTime DateTimeUpdated { get; set; }
        public DateTime DateTimeCreated { get; set; }
        public string DefaultAudioLanguage { get; set; }
        public string DefaultSubtitleLanguage { get; set; }
        public DateTime? EpisodeAddedDate { get; set; }
        public DateTime? LatestEpisodeAirDate { get; set; }
        public DayOfWeek? AirsOn { get; set; }
        public int MissingEpisodeCount { get; set; }
        public int MissingEpisodeCountGroups { get; set; }
        public int HiddenMissingEpisodeCount { get; set; }
        public int HiddenMissingEpisodeCountGroups { get; set; }
        public int LatestLocalEpisodeNumber { get; set; }
        public string SeriesNameOverride { get; set; }

        public string DefaultFolder { get; set; }

        /// <summary>
        /// Which source the series is identified by.
        /// 0 = AniDB anime (the historical behaviour), 1 = TMDB show.
        /// </summary>
        public int IdentitySource { get; set; }

        /// <summary>
        /// The TMDB show the series is identified by, when
        /// <see cref="IdentitySource"/> is 1.
        /// </summary>
        public int? TmdbShowID { get; set; }

        /// <summary>
        /// Per-field choice of metadata source, as a small JSON object, e.g.
        /// <c>{"title":1,"description":1,"images":1}</c> where 0 is AniDB and 1
        /// is TMDB. A field left out follows the global settings.
        /// </summary>
        public string SourcePreferences { get; set; }

        #endregion
    }
}