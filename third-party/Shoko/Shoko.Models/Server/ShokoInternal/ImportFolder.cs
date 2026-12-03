namespace Shoko.Models.Server
{
    public class ImportFolder
    {
        /// <summary>AniDB is picked automatically while scanning (historical behaviour).</summary>
        public const int IdentityStateLegacy = 0;

        /// <summary>The user is picking an identity; scanning is paused.</summary>
        public const int IdentityStatePending = 1;

        /// <summary>The identity is locked and scanning may run.</summary>
        public const int IdentityStateConfirmed = 2;

        /// <summary>The identity comes from an AniDB anime.</summary>
        public const int IdentitySourceAniDB = 0;

        /// <summary>The identity comes from a TMDB show.</summary>
        public const int IdentitySourceTmdb = 1;

        public int ImportFolderID { get; set; }
        public int ImportFolderType { get; set; }
        public string ImportFolderName { get; set; }
        public string ImportFolderLocation { get; set; }
        public int IsWatched { get; set; }
        public int IsDropSource { get; set; }
        public int IsDropDestination { get; set; }

        /// <summary>
        /// How the identity of the works in this folder is established.
        /// 0 = legacy (AniDB is chosen automatically while scanning),
        /// 1 = pending (the user is picking an identity, scanning is paused),
        /// 2 = confirmed (the identity is locked and scanning may run).
        /// </summary>
        public int IdentityState { get; set; }

        /// <summary>
        /// Which source the confirmed identity comes from.
        /// 0 = AniDB anime, 1 = TMDB show.
        /// </summary>
        public int IdentitySource { get; set; }

        /// <summary>
        /// The AniDB anime id or the TMDB show id of the confirmed identity.
        /// </summary>
        public int IdentityProviderID { get; set; }

        /// <summary>
        /// The Shoko series created for the confirmed identity, if any.
        /// </summary>
        public int? IdentitySeriesID { get; set; }
    }
}
