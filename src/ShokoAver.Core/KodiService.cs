using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ShokoAver.Core;

public sealed record KodiExportResult(int CreatedNfo, int UpdatedNfo, int KeptNfo, int WrittenImages);

public sealed record KodiRow(string Status, string Video, string Target, string Title, int Episode, int SeriesId, int EpisodeId, string Note)
{
    public string FileName => Path.GetFileName(Video);
    public List<(string Old, string New)> Moves { get; init; } = [];
    public XDocument? EpisodeNfo { get; init; }
    public XDocument? SeriesNfo { get; init; }
    public JsonElement Poster { get; init; }
    public JsonElement Backdrop { get; init; }
    public JsonElement Thumbnail { get; init; }
}

public sealed partial class KodiService(ShokoClient client, Func<byte[], byte[]>? jpegEncoder = null,Func<int,string?>? posterOverride=null)
{
    public static XDocument CreateSeriesNfo(JsonElement show, int seriesId)
    {
        var root = new XElement("tvshow", new XElement("title", show.Text("Name")), new XElement("plot", show.Text("Description")));
        var anidb = show.Int("IDs", "AniDB");
        var provider = show.Int("IdentityProviderID");
        var tmdbPrimary = show.Int("IdentitySource") == 1;
        if (anidb <= 0 && !tmdbPrimary && provider > 0) anidb = provider;
        var tmdbIds = show.At("IDs", "TMDB", "Show").Rows().Select(x => x.ValueKind == JsonValueKind.Number ? x.Int() : x.Int("ID")).Where(x => x > 0).Distinct().ToArray();
        // A flattened show can have several links: never choose an arbitrary auxiliary identity.
        var tmdb = tmdbPrimary && provider > 0 ? provider : tmdbIds.Length == 1 ? tmdbIds[0] : 0;
        var primary = tmdbPrimary && tmdb > 0 ? "tmdb" : anidb > 0 ? "anidb" : tmdb > 0 ? "tmdb" : "shoko";
        void Add(string source, int id) { if (id > 0) root.Add(new XElement("uniqueid", new XAttribute("type", source), new XAttribute("default", source == primary ? "true" : "false"), id)); }
        Add("anidb", anidb); Add("tmdb", tmdb); Add("shoko", seriesId);
        return new XDocument(root);
    }

    public async Task<List<KodiRow>> PlanExportAsync(IEnumerable<string> roots, int season, bool overwrite, IProgress<string>? progress, CancellationToken ct)
    {
        var rows = new List<KodiRow>(); var details = new Dictionary<int, JsonElement>();
        foreach (var root in roots) foreach (var path in Files.Videos(root, ct))
            {
                ct.ThrowIfCancellationRequested(); progress?.Report($"正在生成第 {rows.Count + 1} 条导出计划");
                try
                {
                    var matches = (await client.SendAsync("File/PathEndsWith/" + Uri.EscapeDataString(Path.GetFileName(path)), ct: ct)).Rows();
                    if (matches.Length != 1) { rows.Add(new("SKIP", path, "", "", 0, 0, 0, matches.Length == 0 ? "Shoko 中未匹配" : "存在同名文件，请先消除歧义")); continue; }
                    var refs = matches[0].At("SeriesIDs").Rows(); if (refs.Length != 1) { rows.Add(new("SKIP", path, "", "", 0, 0, 0, "跨系列文件需手动确认")); continue; }
                    var eps = refs[0].At("EpisodeIDs").Rows(); if (eps.Length != 1) { rows.Add(new("SKIP", path, "", "", 0, 0, 0, "多集文件暂不自动导出")); continue; }
                    var episodeId = eps[0].Int("ID");
                    if (episodeId <= 0) { rows.Add(new("SKIP", path, "", "", 0, 0, 0, "文件关联尚未建立本地分集，请先完成导入")); continue; }
                    var episode = await client.SendAsync($"Episode/{episodeId}", ct: ct);
                    // File cross-references group by AniDB anime. After a TMDB merge,
                    // their series ID may be null or refer to an old auxiliary series.
                    // The episode owns the authoritative parent and flattened number.
                    var seriesId = episode.Int("IDs", "ParentSeries");
                    if (seriesId <= 0) { rows.Add(new("ERROR", path, "", "", 0, 0, episodeId, "分集缺少所属系列，无法安全生成 NFO")); continue; }
                    if (!details.TryGetValue(seriesId, out var show)) { show = await client.SendAsync($"Series/{seriesId}", ct: ct); details[seriesId] = show; }
                    var number = episode.Int("Number"); if (number <= 0) { rows.Add(new("SKIP", path, "", "", 0, seriesId, episodeId, "无法确定分集编号")); continue; }
                    var epXml = new XDocument(new XElement("episodedetails", new XElement("title", episode.Text("Name")), new XElement("showtitle", show.Text("Name")), new XElement("season", season), new XElement("episode", number), new XElement("plot", episode.Text("Description")), new XElement("uniqueid", new XAttribute("type", "shoko"), episodeId)));
                    var showXml = CreateSeriesNfo(show, seriesId);
                    var target = Path.ChangeExtension(path, ".nfo"); var showPath = Path.Combine(Path.GetDirectoryName(path)!, "tvshow.nfo");
                    var status = !overwrite && File.Exists(target) && File.Exists(showPath) ? "UNCHANGED" : "CREATE";
                    rows.Add(new KodiRow(status, path, target, show.Text("Name"), number, seriesId, episodeId, status == "UNCHANGED" ? "NFO 已存在；勾选图片时仍会补齐缺失图片" : "按 SourceEpisodeNumber / Episode.Number 导出")
                    {
                        EpisodeNfo = epXml,
                        SeriesNfo = showXml,
                        Poster = show.At("Images", "Posters").Rows().FirstOrDefault(),
                        Backdrop = show.At("Images", "Backdrops").Rows().FirstOrDefault(),
                        Thumbnail = episode.At("Images", "Thumbnails").Rows().FirstOrDefault()
                    });
                }
                catch (ShokoApiException e) { rows.Add(new("ERROR", path, "", "", 0, 0, 0, $"无法读取 Shoko 元数据（HTTP {e.Status}）")); }
            }
        return rows;
    }
    public async Task<List<KodiRow>> PlanRenameAsync(IEnumerable<string> roots, int season, IProgress<string>? progress, CancellationToken ct)
    {
        var directories = roots.ToArray();
        var rows = await Task.Run(() => PlanRename(directories, season, ct), ct);
        try
        {
            var metadata = (await PlanExportAsync(directories, season, false, progress, ct))
                .DistinctBy(r => r.Video, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(r => r.Video, StringComparer.OrdinalIgnoreCase);
            return rows.Select(row => metadata.TryGetValue(row.Video, out var source) && source.EpisodeNfo is not null
                ? row with { EpisodeNfo = source.EpisodeNfo, SeriesNfo = source.SeriesNfo, SeriesId = source.SeriesId, EpisodeId = source.EpisodeId }
                : row with { Note = row.Note + "；未取得媒体库分集资料，使用本地 NFO 信息" }).ToList();
        }
        catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException && !ct.IsCancellationRequested)
        {
            return rows.Select(row => row with { Note = row.Note + "；媒体库暂不可用，使用本地 NFO 信息" }).ToList();
        }
    }
    public static List<KodiRow> PlanRename(IEnumerable<string> roots, int season, CancellationToken ct)
    {
        var rows = new List<KodiRow>(); var allTargets = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots) foreach (var video in Files.Videos(root, ct))
            {
                var stem = Path.Combine(Path.GetDirectoryName(video)!, Path.GetFileNameWithoutExtension(video)); var nfo = stem + ".nfo"; var title = ""; var ep = 0;
                XDocument? episodeNfo = null;
                if (File.Exists(nfo)) try { episodeNfo = Files.ReadXml(nfo); title = episodeNfo.Root?.Element("showtitle")?.Value ?? ""; int.TryParse(episodeNfo.Root?.Element("episode")?.Value, out ep); } catch (System.Xml.XmlException) { }
                var match = EpisodePattern().Match(Path.GetFileNameWithoutExtension(video)); if (ep == 0 && match.Success) int.TryParse(match.Groups[1].Value, out ep);
                if (title.Length == 0 && match.Success) title = Path.GetFileNameWithoutExtension(video)[..match.Index].Trim(' ', '.', '-', '_');
                if (title.Length == 0) title = Path.GetFileName(Path.GetDirectoryName(video)) ?? "";
                if (ep <= 0) { rows.Add(new KodiRow("SKIP", video, "", title, 0, 0, 0, "NFO 和文件名中均无明确分集号") { EpisodeNfo = episodeNfo }); continue; }
                var targetStem = Path.Combine(Path.GetDirectoryName(video)!, Files.SafeName(title) + $" S{season:00}E{ep:00}"); var target = targetStem + Path.GetExtension(video);
                var moves = new List<(string Old, string New)> { (video, target) };
                foreach (var file in Directory.GetFiles(Path.GetDirectoryName(video)!))
                {
                    if (file.Equals(video, StringComparison.OrdinalIgnoreCase) || !file.StartsWith(stem, StringComparison.OrdinalIgnoreCase)) continue;
                    var suffix = file[stem.Length..]; if (suffix.StartsWith('.') || suffix.StartsWith('-')) moves.Add((file, targetStem + suffix));
                }
                var status = video.Equals(target, StringComparison.OrdinalIgnoreCase) ? "UNCHANGED" : moves.Any(m => !m.Old.Equals(m.New, StringComparison.OrdinalIgnoreCase) && File.Exists(m.New)) ? "CONFLICT" : "RENAME";
                foreach (var m in moves) { allTargets.TryGetValue(m.New, out var count); allTargets[m.New] = count + 1; }
                rows.Add(new KodiRow(status, video, target, title, ep, 0, 0, "只重命名，已有目标不覆盖") { Moves = moves, EpisodeNfo = episodeNfo });
            }
        return rows.Select(r => r.Status == "RENAME" && r.Moves.Any(m => allTargets[m.New] > 1) ? r with { Status = "CONFLICT", Note = "多条计划指向同一个目标" } : r).ToList();
    }
    public async Task<KodiExportResult> ApplyExportAsync(IEnumerable<KodiRow> rows, bool overwrite, bool art, IProgress<string>? progress, CancellationToken ct)
    {
        var created = 0; var updated = 0; var kept = 0; var images = 0;
        void WriteNfo(string path, XDocument xml)
        {
            var existed = File.Exists(path);
            if (!WriteXml(path, xml, overwrite)) kept++;
            else if (existed) updated++;
            else created++;
        }
        var planned=rows.ToArray();if(planned.Where(r=>r.Status=="CREATE").GroupBy(r=>Path.GetFullPath(r.Target),StringComparer.OrdinalIgnoreCase).Any(g=>g.Count()>1))throw new IOException("计划包含重复的 NFO 目标，请修正后执行。");
        var seriesWritten=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var artworkWritten=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in planned.Where(r => r.Status == "CREATE" || art&&r.Status=="UNCHANGED"))
        {
            ct.ThrowIfCancellationRequested(); progress?.Report($"写入 {row.FileName}"); if (row.EpisodeNfo is null || row.SeriesNfo is null) continue;
            if (row.Status == "CREATE")
            {
                WriteNfo(row.Target, row.EpisodeNfo);
                var seriesPath = Path.Combine(Path.GetDirectoryName(row.Video)!, "tvshow.nfo");
                if (seriesWritten.Add(seriesPath)) WriteNfo(seriesPath, row.SeriesNfo);
            }
            if (art) foreach (var pair in new[] { (row.Poster, "poster.jpg"), (row.Backdrop, "fanart.jpg"), (row.Thumbnail, Path.GetFileNameWithoutExtension(row.Video) + "-thumb.jpg") })
                {
                    var target=Path.Combine(Path.GetDirectoryName(row.Video)!,pair.Item2);if(!artworkWritten.Add(target)||File.Exists(target)&&!overwrite)continue;
                    var image = (pair.Item2=="poster.jpg"?posterOverride?.Invoke(row.SeriesId):null)??await client.ImageAsync(pair.Item1, ct); if (image is not null) { var bytes = await File.ReadAllBytesAsync(image, ct); if (jpegEncoder is not null) bytes = jpegEncoder(bytes); if (overwrite && File.Exists(target)) File.Copy(target, target + "." + DateTime.Now.ToString("yyyyMMdd-HHmmssfff") + ".bak"); if (Files.AtomicBytes(target, bytes, overwrite)) images++; }
                }
        }
        return new(created, updated, kept, images);
    }
    private static bool WriteXml(string path, XDocument xml, bool overwrite) { if (overwrite && File.Exists(path)) File.Copy(path, path + "." + DateTime.Now.ToString("yyyyMMdd-HHmmssfff") + ".bak"); return Files.AtomicText(path, xml.ToString(), overwrite); }
    public static void ApplyRename(IEnumerable<KodiRow> rows, bool fixNfo, CancellationToken ct)
    {
        var executable=rows.Where(r=>r.Status=="RENAME").ToArray();
        if(executable.SelectMany(r=>r.Moves).GroupBy(m=>Path.GetFullPath(m.New),StringComparer.OrdinalIgnoreCase).Any(g=>g.Count()>1))throw new IOException("编辑后的计划存在重复目标，请修正后执行。");
        if(executable.SelectMany(r=>r.Moves).Any(m=>!File.Exists(m.Old)||!m.Old.Equals(m.New,StringComparison.OrdinalIgnoreCase)&&File.Exists(m.New)))throw new IOException("文件状态已改变或目标已存在，请重新检查计划。");
        foreach (var row in executable)
        {
            ct.ThrowIfCancellationRequested(); if (row.Moves.Any(m => !File.Exists(m.Old) || !m.Old.Equals(m.New, StringComparison.OrdinalIgnoreCase) && File.Exists(m.New))) throw new IOException("文件状态已改变，请重新生成计划。");
            var moved = new List<(string Old, string New)>();
            try
            {
                foreach (var move in row.Moves) { if (move.Old.Equals(move.New, StringComparison.OrdinalIgnoreCase)) continue; File.Move(move.Old, move.New, false); moved.Add(move); }
                if (fixNfo) { var nfo = Path.ChangeExtension(row.Target, ".nfo"); if (File.Exists(nfo)) { var xml = Files.ReadXml(nfo); var season = Regex.Match(row.Target, @"S(\d+)E", RegexOptions.IgnoreCase); xml.Root?.SetElementValue("season", int.Parse(season.Groups[1].Value)); WriteXml(nfo, xml, true); } }
            }
            catch { foreach (var move in moved.AsEnumerable().Reverse()) if (File.Exists(move.New) && !File.Exists(move.Old)) File.Move(move.New, move.Old, false); throw; }
        }
    }
    public static void Report(string file, IEnumerable<KodiRow> rows) { string Q(string v) => '"' + v.Replace("\"", "\"\"") + '"'; Files.AtomicText(file, "Status,Video,Target,Title,Episode,Note\r\n" + string.Join("\r\n", rows.Select(r => string.Join(',', new[] { r.Status, r.Video, r.Target, r.Title, r.Episode.ToString(), r.Note }.Select(Q)))), true); }
    [GeneratedRegex(@"(?:S\d{1,3}E|(?:^|[ ._-])E)(\d{1,4})", RegexOptions.IgnoreCase)] private static partial Regex EpisodePattern();
}
