using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;
using ShokoAver.Core;

namespace ShokoAver.Jav;

public sealed record LocalMovie(string Path, string Number, string Title, string Actors, string Maker, string Date,
    string? Poster, bool HasNfo, long Bytes, string Fingerprint, JavMovie? Metadata)
{
    public string FileName => System.IO.Path.GetFileName(Path);
    public bool NeedsMatch => Metadata is null;
    public bool HasCustomPoster { get; init; }
    public bool HasCover => Poster is not null && File.Exists(Poster);
    public string State => !File.Exists(Path) ? "文件离线" : HasNfo && HasCover ? "资料完整" : !HasNfo && !HasCover ? "缺 NFO / 封面" : !HasNfo ? "缺 NFO" : "缺封面";
}

public sealed partial class JavLibrary
{
    private readonly string database;
    public JavLibrary(string database)
    {
        this.database = database; Directory.CreateDirectory(System.IO.Path.GetDirectoryName(database)!);
        using var db = Open(); using var cmd = db.CreateCommand(); cmd.CommandText = "CREATE TABLE IF NOT EXISTS library(path TEXT PRIMARY KEY COLLATE NOCASE,payload TEXT NOT NULL);CREATE TABLE IF NOT EXISTS history(number TEXT PRIMARY KEY COLLATE NOCASE,payload TEXT NOT NULL,updated TEXT NOT NULL);CREATE TABLE IF NOT EXISTS edits(path TEXT PRIMARY KEY COLLATE NOCASE,payload TEXT NOT NULL);CREATE TABLE IF NOT EXISTS artwork(path TEXT PRIMARY KEY COLLATE NOCASE,payload TEXT,poster TEXT);CREATE TABLE IF NOT EXISTS original_posters(path TEXT PRIMARY KEY COLLATE NOCASE,poster TEXT NOT NULL);"; cmd.ExecuteNonQuery();
    }
    private SqliteConnection Open() { var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Pooling = false }.ToString()); c.Open(); return c; }
    public List<LocalMovie> All()
    {
        using var db = Open(); using var c = db.CreateCommand(); c.CommandText = "SELECT library.payload,edits.payload,artwork.poster FROM library LEFT JOIN edits ON library.path=edits.path LEFT JOIN artwork ON library.path=artwork.path"; using var r = c.ExecuteReader(); var items = new List<LocalMovie>(); while (r.Read()) { try { var item = JsonSerializer.Deserialize<LocalMovie>(r.GetString(0)); if (item is not null) { var edit=r.IsDBNull(1)?null:JsonSerializer.Deserialize<JavMovie>(r.GetString(1));item=edit is null?item with {Title=DisplayTitle(item.Title,item.Number)}:WithMetadata(item,edit);if(!r.IsDBNull(2)&&File.Exists(r.GetString(2)))item=item with{Poster=r.GetString(2),HasCustomPoster=true};items.Add(item); } } catch (JsonException) { } }
        return items;
    }
    public int ImportLegacy(string path)
    {
        using var old = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.GetFullPath(path), Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()); old.Open(); using var c = old.CreateCommand(); c.CommandText = "SELECT * FROM videos"; using var r = c.ExecuteReader(); var count = 0; var names = Enumerable.Range(0, r.FieldCount).Select(r.GetName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        while (r.Read())
        {
            string T(string field) => names.Contains(field) && !r.IsDBNull(r.GetOrdinal(field)) ? Convert.ToString(r[field], System.Globalization.CultureInfo.InvariantCulture) ?? "" : "";
            var file = T("path"); if (file.Length == 0) continue; string[] Items(string value) { try { return JsonSerializer.Deserialize<string[]>(value) ?? []; } catch (JsonException) { return value.Split([',', '/'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries); } }
            var movie = new JavMovie(T("number"), T("number"), T("title"), Items(T("actresses")), T("maker"), T("release_date"), null, "", Items(T("tags")), int.TryParse(T("duration"), out var d) ? d : null, "legacy") { Director = T("director"), Series = T("series"), Label = T("label") }; Remember(movie);
            Save(new LocalMovie(file, movie.Number, movie.Title, string.Join(" / ", movie.Actors), movie.Maker, movie.Date, T("cover_path"), T("has_nfo") is "1" or "True" or "true", long.TryParse(T("size_bytes"), out var size) ? size : 0, "legacy", movie)); count++;
        }
        return count;
    }
    public void Save(LocalMovie item) { using var db = Open(); using var c = db.CreateCommand(); c.CommandText = "INSERT INTO library(path,payload) VALUES($path,$payload) ON CONFLICT(path) DO UPDATE SET payload=excluded.payload"; c.Parameters.AddWithValue("$path", item.Path); c.Parameters.AddWithValue("$payload", JsonSerializer.Serialize(item)); c.ExecuteNonQuery(); }
    public int RemoveRecords(IEnumerable<string> paths)
    {
        var selected=paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(selected.Any(string.IsNullOrWhiteSpace))throw new ArgumentException("影片记录路径不能为空。");
        using var db=Open();using var tx=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="DELETE FROM library WHERE path=$path";var parameter=cmd.Parameters.Add("$path",SqliteType.Text);var count=0;
        foreach(var path in selected){parameter.Value=path;count+=cmd.ExecuteNonQuery();}foreach(var table in new[]{"edits","artwork","original_posters"}){cmd.CommandText=$"DELETE FROM {table} WHERE path=$path";foreach(var path in selected){parameter.Value=path;cmd.ExecuteNonQuery();}}tx.Commit();return count;
    }
    public void Backup(string path){Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);using var source=Open();using var target=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=path,Pooling=false}.ToString());target.Open();source.BackupDatabase(target);}
    public LocalMovie SaveMetadata(string path,JavMovie metadata)
    {
        if(string.IsNullOrWhiteSpace(metadata.Title))throw new ArgumentException("作品标题不能为空。");
        var item=All().SingleOrDefault(m=>m.Path.Equals(path,StringComparison.OrdinalIgnoreCase))??throw new ArgumentException("媒体库条目已不存在，请刷新。");
        using var db=Open();using var c=db.CreateCommand();c.CommandText="INSERT INTO edits(path,payload) VALUES($path,$payload) ON CONFLICT(path) DO UPDATE SET payload=excluded.payload";c.Parameters.AddWithValue("$path",path);c.Parameters.AddWithValue("$payload",JsonSerializer.Serialize(metadata));c.ExecuteNonQuery();return WithMetadata(item,metadata);
    }
    private static LocalMovie WithMetadata(LocalMovie item,JavMovie m)=>item with{Number=m.Number,Title=m.Title,Actors=string.Join(" / ",m.Actors),Maker=m.Maker,Date=m.Date,Metadata=m};
    public static string DisplayTitle(string title,string number)
    {
        if(string.IsNullOrWhiteSpace(number))return title;
        var cleaned=Regex.Replace(title,@"^\s*(?:\["+Regex.Escape(number)+@"\]|【"+Regex.Escape(number)+@"】|"+Regex.Escape(number)+@"(?=\s))\s*", "",RegexOptions.IgnoreCase);
        return string.IsNullOrWhiteSpace(cleaned)?title:cleaned;
    }
    public void Remember(JavMovie movie) { using var db = Open(); using var c = db.CreateCommand(); c.CommandText = "INSERT INTO history(number,payload,updated) VALUES($n,$p,$t) ON CONFLICT(number) DO UPDATE SET payload=excluded.payload,updated=excluded.updated"; c.Parameters.AddWithValue("$n", movie.Number); c.Parameters.AddWithValue("$p", JsonSerializer.Serialize(movie)); c.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("O")); c.ExecuteNonQuery(); }
    public JavMovie[] History() { using var db = Open(); using var c = db.CreateCommand(); c.CommandText = "SELECT payload FROM history ORDER BY updated DESC LIMIT 500"; using var r = c.ExecuteReader(); var list = new List<JavMovie>(); while (r.Read()) { var movie = JsonSerializer.Deserialize<JavMovie>(r.GetString(0)); if (movie is not null) list.Add(movie); } return list.ToArray(); }
    public async Task<List<LocalMovie>> ScanAsync(IEnumerable<string> roots, IProgress<string>? progress, CancellationToken ct)
    {
        return await Task.Run(() =>
        {
            var cached = All().ToDictionary(m => m.Path, StringComparer.OrdinalIgnoreCase); var scanned = new List<LocalMovie>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var count = 0;
            foreach (var root in roots.Where(Directory.Exists)) foreach (var path in Files.Videos(root, ct))
                {
                    if (!seen.Add(path)) continue; ct.ThrowIfCancellationRequested();
                    var item = Read(path); if (cached.TryGetValue(path, out var old) && old.Fingerprint == item.Fingerprint) item = old; else Save(item); scanned.Add(item);
                    if (++count % 10 == 0) progress?.Report($"已读取 {count} 部影片");
                }
            return scanned;
        }, ct);
    }
    public static LocalMovie Read(string path)
    {
        var file = new FileInfo(path); var stem = System.IO.Path.Combine(file.DirectoryName!, System.IO.Path.GetFileNameWithoutExtension(file.Name));
        var nfo = File.Exists(stem + ".nfo") ? stem + ".nfo" : System.IO.Path.Combine(file.DirectoryName!, "movie.nfo");
        var cover = new[] { stem + "-poster.jpg", stem + "-poster.png", stem + ".jpg", System.IO.Path.Combine(file.DirectoryName!, "poster.jpg"), System.IO.Path.Combine(file.DirectoryName!, "folder.jpg") }.FirstOrDefault(File.Exists);
        var number = FindNumber(file.Name); var title = System.IO.Path.GetFileNameWithoutExtension(file.Name); var actors = ""; var maker = ""; var date = ""; JavMovie? metadata = null;
        if (File.Exists(nfo)) try
            {
                var doc = Files.ReadXml(nfo); string T(string name) => doc.Root?.Element(name)?.Value ?? "";
                title = T("title").Length > 0 ? T("title") : title; number = T("num").Length > 0 ? T("num") : T("id").Length > 0 ? T("id") : number;
                var cast = doc.Descendants("actor").Select(a => a.Element("name")?.Value ?? "").Where(s => s.Length > 0).ToArray(); actors = string.Join(" / ", cast); maker = T("studio"); date = T("premiered");
                metadata = new JavMovie(number, number, title, cast, maker, date, cover is null ? null : new Uri(cover), T("plot"), doc.Descendants("tag").Select(t => t.Value).ToArray(), int.TryParse(T("runtime"), out var length) ? length : null, "nfo")
                { Samples=doc.Root?.Elements("thumb").Where(e=>(string?)e.Attribute("aspect")=="screenshot").Select(e=>e.Value).ToArray()??[],DetailUrl=T("website"),Director = T("director"), Series = T("set"), Rating = double.TryParse(T("rating"), System.Globalization.CultureInfo.InvariantCulture, out var rate) ? rate / 2 : null };
            }
            catch (Exception e) when (e is System.Xml.XmlException or IOException) { }
        string Stamp(string? f) { if (f is null || !File.Exists(f)) return ""; var info = new FileInfo(f); return $"{info.Length}:{info.LastWriteTimeUtc.Ticks}"; }
        title=DisplayTitle(title,number);if(metadata is not null)metadata=metadata with{Title=title};
        return new LocalMovie(path, number, title, actors, maker, date, cover, File.Exists(nfo), file.Length, Stamp(path) + ":" + Stamp(nfo) + ":" + Stamp(cover), metadata);
    }
    public static string FindNumber(string name) { var m = NumberRegex().Match(name); return m.Success ? $"{m.Groups[1].Value.ToUpperInvariant()}-{m.Groups[2].Value}" : ""; }
    [GeneratedRegex(@"(?<![A-Za-z])([A-Za-z]{2,10})[-_ ]?(\d{2,6})(?!\d)")]
    private static partial Regex NumberRegex();
}


