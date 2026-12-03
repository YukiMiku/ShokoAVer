using System;

namespace Shoko.Models.Server
{
    public class AnimeEpisode
    {
        /// <summary>
        /// Local <see cref="AnimeEpisode"/> id.
        /// </summary>
        public int AnimeEpisodeID { get; set; }

        /// <summary>
        /// Local <see cref="AnimeSeries"/> id.
        /// </summary>
        public int AnimeSeriesID { get; set; }

        /// <summary>
        /// The universally unique anidb episode id.
        /// </summary>
        /// <remarks>
        /// Also see <seealso cref="AniDB_Episode"/> for a local representation
        /// of the anidb episode data.
        /// </remarks>
        public int AniDB_EpisodeID { get; set; }

        /// <summary>
        /// Timestamp for when the entry was first created.
        /// </summary>
        public DateTime DateTimeCreated { get; set; }

        /// <summary>
        /// Timestamp for when the entry was last updated.
        /// </summary>
        public DateTime DateTimeUpdated { get; set; }

        /// <summary>
        /// Hidden episodes will not show up in the UI unless explictly
        /// requested, and will also not count towards the unwatched count for
        /// the series.
        /// </summary>
        public bool IsHidden { get; set; }

        /// <summary>
        /// The episode number to show when the series is identified by a TMDB
        /// show, where the whole show is numbered as one flat season.
        /// </summary>
        /// <remarks>
        /// Null keeps the historical behaviour, i.e. the number from the
        /// linked <see cref="AniDB_Episode"/>.
        /// </remarks>
        public int? SourceEpisodeNumber { get; set; }

        /// <summary>
        /// The TMDB episode the episode maps to, when the series is identified
        /// by a TMDB show.
        /// </summary>
        public int? TmdbEpisodeID { get; set; }

        /// <summary>
        /// Per-field choice of metadata source, as a small JSON object, e.g.
        /// <c>{"title":0,"description":1}</c> where 0 is AniDB and 1 is TMDB.
        /// A field left out follows the global settings.
        /// </summary>
        public string SourcePreferences { get; set; }
    }
}
