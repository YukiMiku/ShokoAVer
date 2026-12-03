using System.Xml.Linq;

namespace ShokoAver.Core;

public sealed class KodiDraft
{
    public required KodiRow Original { get; init; }
    public string FileName => Original.FileName;
    public string Status { get; set; } = "SKIP";
    public string Target { get; set; } = "";
    public string Title { get; set; } = "";
    public string EpisodeTitle { get; set; } = "";
    public string Season { get; set; } = "1";
    public string Episode { get; set; } = "";
    public string Description { get; set; } = "";
    public string Note { get; set; } = "";
    public static KodiDraft From(KodiRow row, int season) => new()
    {
        Original=row,Status=row.Status,Target=row.Target,Title=row.Title,
        EpisodeTitle=row.EpisodeNfo?.Root?.Element("title")?.Value??"",
        Season=season.ToString(),Episode=row.Episode>0?row.Episode.ToString():"",
        Description=row.EpisodeNfo?.Root?.Element("plot")?.Value??"",Note=row.Note
    };
    public KodiRow Build(bool rename)
    {
        var state=Status.Trim().ToUpperInvariant();
        if(!new[]{"CREATE","SKIP","UNCHANGED","ERROR","CONFLICT","RENAME"}.Contains(state))throw new ArgumentException("未知计划状态。");
        if(state is "SKIP" or "ERROR" or "CONFLICT")return Original with{Status=state,Note=Note};
        if(!int.TryParse(Season,out var season)||season<0||season>999||!int.TryParse(Episode,out var episode)||episode<=0||Title.Trim().Length==0)throw new ArgumentException($"{FileName}：请填写作品标题、有效季号和集号。");
        var directory=Path.GetDirectoryName(Path.GetFullPath(Original.Video))!;
        if(rename)
        {
            if(state=="CREATE")throw new ArgumentException("改名模式请使用 RENAME 状态。");
            var target=string.IsNullOrWhiteSpace(Target)||Target==Original.Target?Path.Combine(directory,Files.SafeName(Title)+$" S{season:00}E{episode:00}"+Path.GetExtension(Original.Video)):Path.GetFullPath(Target);
            if(!Path.GetDirectoryName(target)!.Equals(directory,StringComparison.OrdinalIgnoreCase)||!Path.GetExtension(target).Equals(Path.GetExtension(Original.Video),StringComparison.OrdinalIgnoreCase))throw new ArgumentException("整理仅允许同目录改名，并保留影片扩展名。");
            var stem=Path.Combine(directory,Path.GetFileNameWithoutExtension(Original.Video));var newStem=Path.Combine(directory,Path.GetFileNameWithoutExtension(target));
            var moves=new List<(string Old,string New)>{(Original.Video,target)};
            foreach(var file in Directory.GetFiles(directory)){if(file.Equals(Original.Video,StringComparison.OrdinalIgnoreCase)||!file.StartsWith(stem,StringComparison.OrdinalIgnoreCase))continue;var suffix=file[stem.Length..];if(suffix.StartsWith('.')||suffix.StartsWith('-'))moves.Add((file,newStem+suffix));}
            return Original with{Status=state,Target=target,Title=Title,Episode=episode,Note=Note,Moves=moves};
        }
        if(state=="RENAME")throw new ArgumentException("导出模式请使用 CREATE 状态。");
        var output=string.IsNullOrWhiteSpace(Target)?Path.ChangeExtension(Original.Video,".nfo"):Path.GetFullPath(Target);
        if(!Path.GetExtension(output).Equals(".nfo",StringComparison.OrdinalIgnoreCase)||!Path.GetDirectoryName(output)!.Equals(directory,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("NFO 目标必须是影片同目录下的 .nfo 文件。");
        var xml=new XDocument(new XElement("episodedetails",new XElement("title",string.IsNullOrWhiteSpace(EpisodeTitle)?$"第 {episode} 集":EpisodeTitle),new XElement("showtitle",Title),new XElement("season",season),new XElement("episode",episode),new XElement("plot",Description)));
        var show=Original.SeriesNfo is null?new XDocument(new XElement("tvshow")):new XDocument(Original.SeriesNfo);show.Root!.SetElementValue("title",Title);
        if(Original.EpisodeId>0)xml.Root!.Add(new XElement("uniqueid",new XAttribute("type","shoko"),Original.EpisodeId));
        return Original with{Status=state,Target=output,Title=Title,Episode=episode,Note=Note,EpisodeNfo=xml,SeriesNfo=show};
    }
}
