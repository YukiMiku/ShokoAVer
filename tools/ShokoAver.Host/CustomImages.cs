using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Shoko.Server.Repositories;
using SkiaSharp;

[assembly: HostingStartup(typeof(ShokoAver.Host.ImageHostingStartup))]
namespace ShokoAver.Host;

public sealed class ImageHostingStartup : IHostingStartup
{
    public void Configure(IWebHostBuilder builder) => builder.ConfigureServices(services => services.AddControllers(options=>{options.Filters.Add<LocalMetadataFilter>();options.Filters.Add<IdentityRecoveryFilter>();}).AddApplicationPart(typeof(CustomImagesController).Assembly));
}

[ApiController, ApiVersionNeutral, Authorize]
[Route("/api/local/episodes/{episodeId:int}/image")]
public sealed class CustomImagesController : ControllerBase
{
    private static readonly ConcurrentDictionary<int, object> Gates = new();
    internal static string Root => Path.Combine(Shoko.Server.Utilities.Utils.SettingsProvider.GetSettings().ImagesPath, "Shoko", "episodes");
    internal static string? Existing(int id) => new[] { "jpg", "png", "webp" }.Select(ext => Path.Combine(Root, $"{id}.{ext}")).FirstOrDefault(System.IO.File.Exists);
    private static bool Valid(int id) => id > 0 && RepoFactory.AnimeEpisode.GetByID(id) is not null;

    [HttpGet]
    [HttpGet("/api/v3.0/Image/Shoko/Thumbnail/{episodeId:int}")]
    [HttpGet("/api/v3/Image/Shoko/Thumbnail/{episodeId:int}")]
    public IActionResult Get(int episodeId)
    {
        if (!Valid(episodeId)) return NotFound(); lock (Gates.GetOrAdd(episodeId, _ => new()))
        {
            var file = Existing(episodeId); if (file is null) return NotFound(); var bytes = System.IO.File.ReadAllBytes(file); var etag = '"' + Convert.ToHexString(SHA256.HashData(bytes)) + '"'; Response.Headers.ETag = etag;
            if (Request.Headers.IfNoneMatch == etag) return StatusCode(304); return File(bytes, Path.GetExtension(file) == ".jpg" ? "image/jpeg" : Path.GetExtension(file) == ".png" ? "image/png" : "image/webp");
        }
    }
    [HttpPost, Authorize("admin"), RequestSizeLimit(22 * 1024 * 1024)]
    public async Task<IActionResult> Upload(int episodeId, IFormFile file, CancellationToken ct)
    {
        if (!Valid(episodeId)) return NotFound(); if (file.Length is <= 0 or > 20 * 1024 * 1024) return BadRequest("图片必须在 20 MB 以内。");
        await using var input = file.OpenReadStream(); using var memory = new MemoryStream(); await input.CopyToAsync(memory, ct); var bytes = memory.ToArray();
        if (bytes.Length > 20 * 1024 * 1024) return BadRequest("图片过大。"); string extension;
        using (var codec = SKCodec.Create(new SKMemoryStream(bytes))) { if (codec is null) return BadRequest("无法识别图片。"); extension = codec.EncodedFormat switch { SKEncodedImageFormat.Jpeg => "jpg", SKEncodedImageFormat.Png => "png", SKEncodedImageFormat.Webp => "webp", _ => "" }; if (extension.Length == 0) return BadRequest("仅支持 jpg/png/webp。"); if ((long)codec.Info.Width * codec.Info.Height > 40_000_000) return BadRequest("图片尺寸过大。"); using var decoded = SKBitmap.Decode(codec); if (decoded is null) return BadRequest("图片不完整。"); }
        try
        {
            lock (Gates.GetOrAdd(episodeId, _ => new()))
            {
                Directory.CreateDirectory(Root); if ((System.IO.File.GetAttributes(Root) & FileAttributes.ReparsePoint) != 0) return BadRequest("图片目录不可使用链接。");
                var target = Path.Combine(Root, $"{episodeId}.{extension}"); var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try { System.IO.File.WriteAllBytes(temp, bytes); System.IO.File.Move(temp, target, true); } finally { if (System.IO.File.Exists(temp)) System.IO.File.Delete(temp); }
                foreach (var ext in new[] { "jpg", "png", "webp" }) { var old = Path.Combine(Root, $"{episodeId}.{ext}"); if (old != target && System.IO.File.Exists(old)) System.IO.File.Delete(old); }
            }
            return Ok(new { Source = "Shoko", Type = "Thumbnail", ID = episodeId });
        }
        catch (IOException) { return StatusCode(507, "无法写入图片目录，请检查空间或权限。"); }
        catch (UnauthorizedAccessException) { return StatusCode(507, "图片目录不可写。"); }
    }
    [HttpDelete, Authorize("admin")]
    [HttpDelete("/api/v3.0/Episode/{episodeId:int}/Images/Upload")]
    [HttpDelete("/api/v3/Episode/{episodeId:int}/Images/Upload")]
    public IActionResult Delete(int episodeId)
    {
        if (!Valid(episodeId)) return NotFound(); lock (Gates.GetOrAdd(episodeId, _ => new())) foreach (var ext in new[] { "jpg", "png", "webp" }) { var file = Path.Combine(Root, $"{episodeId}.{ext}"); if (System.IO.File.Exists(file)) System.IO.File.Delete(file); }
        return NoContent();
    }
    [HttpPost("/api/local/images/cleanup"), Authorize("admin")]
    public IActionResult Cleanup()
    {
        return Ok(new { Removed = CleanupOrphans() });
    }
    internal static int CleanupOrphans(){var count=0;if(Directory.Exists(Root))foreach(var file in Directory.GetFiles(Root)){if(Path.GetExtension(file) is not(".jpg" or ".png" or ".webp"))continue;if(int.TryParse(Path.GetFileNameWithoutExtension(file),out var id)&&!Valid(id)){lock(Gates.GetOrAdd(id,_=>new())){if(System.IO.File.Exists(file)){System.IO.File.Delete(file);count++;}}}}return count;}
}
