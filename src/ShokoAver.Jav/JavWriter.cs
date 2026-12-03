using System.Net;
using System.Xml.Linq;
using ShokoAver.Core;
using SkiaSharp;

namespace ShokoAver.Jav;

public sealed record WriteResult(string NfoPath, bool NfoWritten, bool PosterWritten, bool FanartWritten, string Message);

public sealed class JavWriter(Uri? proxy = null) : IDisposable
{
    private readonly HttpClient http = new(new SocketsHttpHandler { UseProxy = proxy is not null, Proxy = JavHttp.Proxy(proxy), AutomaticDecompression = DecompressionMethods.All, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(45) };
    public async Task<WriteResult> WriteAsync(JavMovie movie, string? videoPath, string output, bool overwrite, string titleFormat, bool artwork, CancellationToken ct)
    {
        var stem = videoPath is null ? Path.Combine(Path.GetFullPath(output), Files.SafeName(movie.Number)) : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(videoPath))!, Path.GetFileNameWithoutExtension(videoPath));
        var nfo = stem + ".nfo"; var poster = stem + "-poster.jpg"; var fanart = stem + "-fanart.jpg";
        bool p = false, f = false;
        if (artwork && movie.Cover is not null && (!File.Exists(poster) || !File.Exists(fanart) || overwrite))
        {
            var bytes = await DownloadJpegAsync(movie.Cover, ct, CoverReferer(movie));
            Backup(poster, overwrite); Backup(fanart, overwrite);
            p = Files.AtomicBytes(poster, bytes, overwrite); f = Files.AtomicBytes(fanart, bytes, overwrite);
        }
        ct.ThrowIfCancellationRequested(); Backup(nfo, overwrite);
        var xml = BuildNfo(movie, titleFormat, File.Exists(poster) ? Path.GetFileName(poster) : null, File.Exists(fanart) ? Path.GetFileName(fanart) : null);
        var written = Files.AtomicText(nfo, xml.ToString(), overwrite);
        return new WriteResult(nfo, written, p, f, written ? "NFO 已写入" : "已有 NFO 已保留");
    }
    public static XDocument BuildNfo(JavMovie movie, string format, string? poster, string? fanart)
    {
        string Clean(string s) => new(s.Where(c => System.Xml.XmlConvert.IsXmlChar(c)).ToArray());
        var root = new XElement("movie", new XElement("title", Clean(format.Replace("{num}", movie.Number).Replace("{title}", movie.Title))), new XElement("originaltitle", Clean(movie.Title)),
            new XElement("num", movie.Number), new XElement("id", movie.Number), new XElement("uniqueid", new XAttribute("type", "jav"), new XAttribute("default", "true"), movie.Number),
            new XElement("plot", Clean(movie.Description)), new XElement("studio", Clean(movie.Maker)), new XElement("premiered", movie.Date), new XElement("year", movie.Date.Length >= 4 ? movie.Date[..4] : ""),
            new XElement("runtime", movie.DurationMinutes), new XElement("director", Clean(movie.Director)), new XElement("set", Clean(movie.Series)), new XElement("website", movie.DetailUrl), new XElement("mpaa", "JP-18+"));
        foreach (var actor in movie.Actors) root.Add(new XElement("actor", new XElement("name", Clean(actor)))); foreach (var tag in movie.Tags) { root.Add(new XElement("tag", Clean(tag)), new XElement("genre", Clean(tag))); }
        if (movie.Rating.HasValue) root.Add(new XElement("rating", (movie.Rating.Value * 2).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)));
        if (poster is not null) root.Add(new XElement("thumb", new XAttribute("aspect", "poster"), poster), new XElement("poster", poster));
        if (fanart is not null) root.Add(new XElement("fanart", new XElement("thumb", fanart)));
        foreach(var sample in movie.Samples.Distinct())root.Add(new XElement("thumb",new XAttribute("aspect","screenshot"),Clean(sample)));
        return new XDocument(new XDeclaration("1.0", "utf-8", null), root);
    }
    public static Uri CoverReferer(JavMovie movie)
    {
        var source=movie.Source.ToLowerInvariant();
        if(source=="nfo"&&Uri.TryCreate(movie.DetailUrl,UriKind.Absolute,out var detail)){if(detail.Host is "www.javbus.com" or "javbus.com")source="javbus";if(detail.Host is "www.jav321.com" or "jav321.com")source="jav321";}
        return new Uri(source switch{"javbus"=>"https://www.javbus.com/","jav321"=>"https://www.jav321.com/",_=>"https://video.dmm.co.jp/"});
    }
    public async Task<byte[]> DownloadJpegAsync(Uri url, CancellationToken ct,Uri? referer=null)
    {
        if (url.Scheme != "https" || url.UserInfo.Length > 0 || url.IsLoopback || IPAddress.TryParse(url.Host, out _)) throw new InvalidOperationException("封面地址必须是公开 HTTPS 地址。");
        if(!http.DefaultRequestHeaders.UserAgent.Any())http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        using var response = await JavHttp.SendAsync(http,url,null,ct,referer:referer??new Uri("https://video.dmm.co.jp/")); response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > 20 * 1024 * 1024) throw new InvalidOperationException("图片超过 20 MB。");
        await using var stream = await response.Content.ReadAsStreamAsync(ct); using var buffer = new MemoryStream(); var block = new byte[65536]; int read;
        while ((read = await stream.ReadAsync(block, ct)) > 0) { if (buffer.Length + read > 20 * 1024 * 1024) throw new InvalidOperationException("图片超过 20 MB。"); await buffer.WriteAsync(block.AsMemory(0, read), ct); }
        return ToJpeg(buffer.ToArray());
    }
    public static byte[] ToJpeg(byte[] bytes) { using var codec = SKCodec.Create(new SKMemoryStream(bytes)) ?? throw new InvalidDataException("无法识别图片。"); if ((long)codec.Info.Width * codec.Info.Height > 40_000_000) throw new InvalidDataException("图片尺寸过大。"); using var bitmap = SKBitmap.Decode(codec) ?? throw new InvalidDataException("图片解码失败。"); using var image = SKImage.FromBitmap(bitmap); using var data = image.Encode(SKEncodedImageFormat.Jpeg, 92); return data.ToArray(); }
    private static void Backup(string file, bool overwrite) { if (overwrite && File.Exists(file)) File.Copy(file, file + "." + DateTime.Now.ToString("yyyyMMdd-HHmmssfff") + ".bak", false); }
    public void Dispose() => http.Dispose();
}
