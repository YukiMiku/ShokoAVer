namespace ShokoAver.Desktop;
internal static class FreshDefaults
{
    internal const string Json = """
{
  "SettingsVersion": 11,
  "ImagesPath": null,
  "Culture": "en",
  "FirstRun": false,
  "AutoGroupSeries": false,
  "AutoGroupSeriesRelationExclusions": [
    "same setting",
    "character",
    "other"
  ],
  "AutoGroupSeriesUseScoreAlgorithm": false,
  "LoadImageMetadata": false,
  "CachingDatabaseTimeout": 180,
  "Database": {
    "MySqliteDirectory": "",
    "DatabaseBackupDirectory": "",
    "Type": "SQLite",
    "UseDatabaseLock": true,
    "Username": "",
    "Password": "",
    "Schema": "",
    "Host": "",
    "OverrideConnectionString": "",
    "SQLite_DatabaseFile": "JMMServer.db3"
  },
  "Quartz": {
    "DatabaseType": "SQLite",
    "ConnectionString": "",
    "MaxThreadPoolSize": 0,
    "WaitingCacheSize": 100,
    "LimitedConcurrencyOverrides": {
      "HashFileJob": 2
    }
  },
  "Connectivity": {
    "DisabledMonitorServices": []
  },
  "Language": {
    "UseSynonyms": false,
    "SeriesTitleLanguageOrder": [
      "x-main"
    ],
    "SeriesTitleSourceOrder": [
      "AniDB",
      "TMDB"
    ],
    "EpisodeTitleLanguageOrder": [
      "en"
    ],
    "EpisodeTitleSourceOrder": [
      "TMDB",
      "AniDB"
    ],
    "DescriptionLanguageOrder": [
      "en"
    ],
    "DescriptionSourceOrder": [
      "TMDB",
      "AniDB"
    ]
  },
  "AniDb": {
    "Username": null,
    "Password": null,
    "HTTPServerUrl": "http://api.anidb.net:9001",
    "UDPServerAddress": "api.anidb.net",
    "UDPServerPort": 9000,
    "UDPPingFrequency": 60,
    "ClientPort": 4556,
    "AVDumpKey": null,
    "AVDumpClientPort": 4557,
    "DownloadRelatedAnime": false,
    "DownloadReviews": false,
    "DownloadReleaseGroups": false,
    "MyList_AddFiles": false,
    "MyList_StorageState": 1,
    "MyList_DeleteType": 4,
    "MyList_ReadUnwatched": true,
    "MyList_ReadWatched": true,
    "MyList_SetWatched": false,
    "MyList_SetUnwatched": false,
    "MyList_RetainedBackupCount": 30,
    "MyList_UpdateFrequency": 1,
    "Calendar_UpdateFrequency": 1,
    "Anime_UpdateFrequency": 1,
    "File_UpdateFrequency": 4,
    "Notification_UpdateFrequency": 1,
    "Notification_HandleMovedFiles": false,
    "DownloadCharacters": true,
    "DownloadCreators": true,
    "MaxRelationDepth": 1,
    "MinimumHoursToRedownloadAnimeInfo": 24,
    "AutomaticallyImportSeries": false,
    "AVDump": {
      "MaxConcurrency": 1,
      "CreqTimeout": 20,
      "CreqMaxRetries": 3
    },
    "HTTPRateLimit": {
      "BaseRateInSeconds": 2,
      "SlowRateMultiplier": 3,
      "SlowRatePeriodMultiplier": 5,
      "ResetPeriodMultiplier": 60
    },
    "UDPRateLimit": {
      "BaseRateInSeconds": 2,
      "SlowRateMultiplier": 3,
      "SlowRatePeriodMultiplier": 5,
      "ResetPeriodMultiplier": 60
    }
  },
  "TMDB": {
    "AutoLink": false,
    "AutoLinkRestricted": true,
    "ConsiderExistingOtherLinks": false,
    "DownloadAllTitles": false,
    "DownloadAllOverviews": false,
    "DownloadAllContentRatings": false,
    "ImageLanguageOrder": [
      "none",
      "x-main",
      "en"
    ],
    "AutoDownloadCrewAndCast": false,
    "AutoDownloadCollections": false,
    "AutoDownloadAlternateOrdering": false,
    "AutoDownloadBackdrops": true,
    "MaxAutoBackdrops": 10,
    "AutoDownloadPosters": true,
    "MaxAutoPosters": 10,
    "AutoDownloadLogos": true,
    "MaxAutoLogos": 10,
    "AutoDownloadThumbnails": true,
    "MaxAutoThumbnails": 1,
    "AutoDownloadStaffImages": true,
    "MaxAutoStaffImages": 10,
    "AutoDownloadStudioImages": true,
    "UserApiKey": null,
    "ProxyUrl": null
  },
  "Import": {
    "Hasher": {
      "MD5": true,
      "SHA1": true,
      "CRC": true,
      "ForceGeneratesAllHashes": false
    },
    "VideoExtensions": [
      "MKV",
      "AVI",
      "MP4",
      "MOV",
      "OGM",
      "WMV",
      "MPG",
      "MPEG",
      "MK3D",
      "M4V"
    ],
    "Exclude": [
      "[\\\\\\/]\\$RECYCLE\\.BIN[\\\\\\/]",
      "[\\\\\\/]\\.Recycle\\.Bin[\\\\\\/]",
      "[\\\\\\/]\\.Trash-\\d+[\\\\\\/]"
    ],
    "RunOnStart": false,
    "MaxAutoScanAttemptsPerFile": 15,
    "ScanDropFoldersOnStart": false,
    "UseExistingFileWatchedStatus": true,
    "AutomaticallyDeleteDuplicatesOnImport": false,
    "FileLockChecking": true,
    "FileLockWaitTimeMS": 4000,
    "AggressiveFileLockChecking": true,
    "AggressiveFileLockWaitTimeSeconds": 8,
    "SkipDiskSpaceChecks": false,
    "MediaInfoPath": null,
    "MediaInfoTimeoutMinutes": 5
  },
  "Plex": {
    "Libraries": [],
    "Server": ""
  },
  "TraktTv": {
    "Enabled": false,
    "AuthToken": "",
    "RefreshToken": "",
    "TokenExpirationDate": "",
    "SyncFrequency": 4
  },
  "Plugins": {
    "EnabledPlugins": {},
    "Priority": [],
    "Renamer": {
      "EnabledRenamers": {},
      "RelocateOnImport": false,
      "RenameOnImport": false,
      "MoveOnImport": false,
      "AllowRelocationInsideDestinationOnImport": true,
      "DefaultRenamer": "Default"
    }
  },
  "FileQualityFilterEnabled": false,
  "FileQualityPreferences": {
    "Require10BitVideo": true,
    "MaxNumberOfFilesToKeep": 1,
    "PreferredTypes": [
      1,
      0,
      3,
      8,
      7,
      6,
      4,
      5,
      2
    ],
    "PreferredAudioCodecs": [
      "flac",
      "dca",
      "aac",
      "ac3",
      "wmav2",
      "wmapro",
      "adpcm_ms",
      "mp3",
      "mp2",
      "vp6f"
    ],
    "PreferredResolutions": [
      "2160p",
      "1440p",
      "1080p",
      "720p",
      "480p"
    ],
    "PreferredSubGroups": [
      "fffpeeps",
      "doki",
      "commie",
      "horriblesubs"
    ],
    "PreferredVideoCodecs": [
      "hevc",
      "h264",
      "mpeg4",
      "vc1",
      "flv",
      "mpeg2",
      "mpeg1",
      "vp6f"
    ],
    "Prefer8BitVideo": false,
    "AllowDeletionOfImportedFiles": false,
    "RequiredTypes": [
      1,
      6,
      2
    ],
    "RequiredAudioCodecs": {
      "Operator": 3,
      "Value": [
        "flac",
        "dca",
        "aac"
      ]
    },
    "RequiredAudioStreamCount": {
      "Operator": 2,
      "Value": 1
    },
    "RequiredResolutions": {
      "Operator": 2,
      "Value": [
        "1080p"
      ]
    },
    "RequiredSources": {
      "Operator": 3,
      "Value": [
        "bd",
        "dvd"
      ]
    },
    "RequiredSubGroups": {
      "Operator": 4,
      "Value": [
        "horriblesubs"
      ]
    },
    "RequiredSubStreamCount": {
      "Operator": 2,
      "Value": 1
    },
    "RequiredVideoCodecs": {
      "Operator": 3,
      "Value": [
        "hevc",
        "h264"
      ]
    },
    "PreferredSources": [
      "bd",
      "dvd",
      "tv",
      "www",
      "unknown"
    ],
    "AllowDeletingFilesWithMissingInfo": false
  },
  "LogRotator": {
    "Enabled": true,
    "Zip": true,
    "Delete": true,
    "Delete_Days": ""
  },
  "Linux": {
    "UID": -1,
    "GID": -1,
    "Permission": 0
  },
  "Web": {
    "Port": 8111,
    "AutoReplaceWebUIWithIncluded": false,
    "EnableWebUI": false,
    "WebUIPrefix": "webui",
    "WebUIPath": "webui",
    "EnableSwaggerUI": true,
    "SwaggerUIPrefix": "swagger"
  },
  "WebUI_Settings": "",
  "TraceLog": false,
  "SentryOptOut": true
}
""";
}
