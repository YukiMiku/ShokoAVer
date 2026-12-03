using System.Security.Cryptography;
using System.Text.Json;
using ShokoAver.Core;

namespace ShokoAver.Jav;
public sealed partial class JavLibrary
{
    public JavMovie? ArtworkFor(LocalMovie item)
    {
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT payload FROM artwork WHERE path=$p";cmd.Parameters.AddWithValue("$p",item.Path);
        var saved=cmd.ExecuteScalar() as string;var art=saved is null?null:JsonSerializer.Deserialize<JavMovie>(saved);
        if(art is not null&&art.Number.Equals(item.Number,StringComparison.OrdinalIgnoreCase))return art;
        cmd.CommandText="SELECT payload FROM history WHERE number=$p";cmd.Parameters[0].Value=item.Number;var history=cmd.ExecuteScalar() as string;
        return history is not null?JsonSerializer.Deserialize<JavMovie>(history):item.Metadata;
    }
    public void RememberArtwork(string path,JavMovie movie)
    {
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO artwork(path,payload) SELECT $p,$m WHERE EXISTS(SELECT 1 FROM library WHERE path=$p) ON CONFLICT(path) DO UPDATE SET payload=excluded.payload";cmd.Parameters.AddWithValue("$p",path);cmd.Parameters.AddWithValue("$m",JsonSerializer.Serialize(movie));cmd.ExecuteNonQuery();
    }
    public string? DefaultPoster(string path)
    {
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT poster FROM original_posters WHERE path=$p";cmd.Parameters.AddWithValue("$p",path);if(cmd.ExecuteScalar() is string original&&File.Exists(original))return original;cmd.CommandText="SELECT payload FROM library WHERE path=$p";var payload=cmd.ExecuteScalar() as string;return payload is null?null:JsonSerializer.Deserialize<LocalMovie>(payload)?.Poster;
    }
    public LocalMovie SetCustomPoster(string path,byte[]? bytes)
    {
        if(!All().Any(m=>m.Path.Equals(path,StringComparison.OrdinalIgnoreCase)))throw new ArgumentException("媒体库条目已不存在。");
        string? poster=null;
        if(bytes is not null){if(bytes.Length>20*1024*1024)throw new ArgumentException("图片不能超过 20 MB。");var jpeg=JavWriter.ToJpeg(bytes);poster=Path.Combine(Path.GetDirectoryName(database)!,"artwork",Convert.ToHexString(SHA256.HashData(jpeg))+".jpg");Files.AtomicBytes(poster,jpeg,false);}
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO artwork(path,poster) VALUES($p,$i) ON CONFLICT(path) DO UPDATE SET poster=excluded.poster";cmd.Parameters.AddWithValue("$p",path);cmd.Parameters.AddWithValue("$i",(object?)poster??DBNull.Value);cmd.ExecuteNonQuery();return All().Single(m=>m.Path.Equals(path,StringComparison.OrdinalIgnoreCase));
    }
    public static string[] LocalSamples(LocalMovie movie)
    {
        var directory=Path.GetDirectoryName(movie.Path)!;var root=Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        var result=new List<string>();
        foreach(var sample in movie.Metadata?.Samples??[])
        {
            if(Uri.TryCreate(sample,UriKind.Absolute,out var uri)&&!uri.IsFile)continue;
            try{var candidate=Path.GetFullPath(Path.Combine(directory,uri?.IsFile==true?uri.LocalPath:sample));if(candidate.StartsWith(root,StringComparison.OrdinalIgnoreCase)&&File.Exists(candidate))result.Add(candidate);}catch(ArgumentException){}
        }
        var extra=Path.Combine(directory,"extrafanart");if(Directory.Exists(extra))result.AddRange(Directory.EnumerateFiles(extra).Where(IsImage));
        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    private static bool IsImage(string path)=>Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp" or ".bmp";
}

