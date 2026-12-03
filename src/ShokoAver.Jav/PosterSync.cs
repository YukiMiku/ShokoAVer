using System.Xml.Linq;
using System.Security.Cryptography;
using ShokoAver.Core;

namespace ShokoAver.Jav;
public sealed partial class JavLibrary
{
    public LocalMovie SetPosterAndSync(string path,byte[]? chosen)
    {
        var movie=All().Single(m=>m.Path.Equals(path,StringComparison.OrdinalIgnoreCase));
        if(!File.Exists(path))throw new IOException("影片离线，无法同步封面和 NFO。");
        var original=DefaultPoster(path);
        var bytes=chosen is null?(original is not null?File.ReadAllBytes(original):throw new InvalidOperationException("没有可恢复的默认封面。")):chosen;
        if(bytes.Length>20*1024*1024)throw new ArgumentException("图片不能超过 20 MB。");
        bytes=JavWriter.ToJpeg(bytes);
        var stem=Path.Combine(Path.GetDirectoryName(path)!,Path.GetFileNameWithoutExtension(path));var poster=stem+"-poster.jpg";
        var nfo=File.Exists(stem+".nfo")?stem+".nfo":File.Exists(Path.Combine(Path.GetDirectoryName(path)!,"movie.nfo"))?Path.Combine(Path.GetDirectoryName(path)!,"movie.nfo"):stem+".nfo";
        var metadata=movie.Metadata??new JavMovie(movie.Number,movie.Number,movie.Title,[],movie.Maker,movie.Date,null,"",[],null,"manual");
        // Parse before touching images. Preserve every unrelated NFO field, including custom extensions.
        var doc=File.Exists(nfo)?Files.ReadXml(nfo):JavWriter.BuildNfo(metadata,"{title}",null,null);
        var root=doc.Root;if(root?.Name.LocalName!="movie")throw new InvalidDataException("NFO 不是有效的影片资料，未修改封面。");
        var ns=root.Name.Namespace;var name=Path.GetFileName(poster);
        foreach(var e in root.Elements().Where(e=>e.Name.LocalName=="poster"||e.Name.LocalName=="thumb"&&((string?)e.Attribute("aspect") is null or "poster")).ToArray())e.Remove();
        root.Add(new XElement(ns+"thumb",new XAttribute("aspect","poster"),name),new XElement(ns+"poster",name));
        if(original is not null&&File.Exists(original))
        {
            var old=File.ReadAllBytes(original);var saved=Path.Combine(Path.GetDirectoryName(database)!,"artwork","original-"+Convert.ToHexString(SHA256.HashData(old))+Path.GetExtension(original));Files.AtomicBytes(saved,old,false);
            using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="INSERT OR IGNORE INTO original_posters(path,poster) VALUES($p,$i)";cmd.Parameters.AddWithValue("$p",path);cmd.Parameters.AddWithValue("$i",saved);cmd.ExecuteNonQuery();
        }
        var files=new[]{poster,nfo};var snapshots=files.ToDictionary(f=>f,f=>File.Exists(f)?File.ReadAllBytes(f):null);var suffix="."+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+"-"+Guid.NewGuid().ToString("N")[..8]+".bak";
        foreach(var f in files)if(snapshots[f] is {} old)Files.AtomicBytes(f+suffix,old,false);
        try
        {
            Files.AtomicBytes(poster,bytes,true);Files.AtomicText(nfo,doc.ToString(),true);SetCustomPoster(path,chosen is null?null:bytes);Save(Read(path));return All().Single(m=>m.Path.Equals(path,StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            foreach(var f in files){if(snapshots[f] is {} old)Files.AtomicBytes(f,old,true);else if(File.Exists(f))File.Delete(f);}throw;
        }
    }
}
