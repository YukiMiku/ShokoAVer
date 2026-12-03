using System.Text.Json;
using System.Text.RegularExpressions;

namespace ShokoAver.Core;
public sealed record MatchFile(int Id,string Name,string Current,string Location);
public static class MatchFileList
{
    public static MatchFile[] Create(IEnumerable<JsonElement> files)
    {
        var rows=new List<MatchFile>();
        foreach(var file in files)
        {
            // Deleted import locations leave VideoLocal records behind. They are
            // metadata records, not selectable local files, and used to render
            // as empty rows above the real files.
            var location=file.At("Locations").Rows().FirstOrDefault(l=>!string.IsNullOrWhiteSpace(l.Text("RelativePath"))||!string.IsNullOrWhiteSpace(l.Text("AbsolutePath")));
            if(location.ValueKind!=JsonValueKind.Object)continue;
            var path=location.Text("AbsolutePath");if(string.IsNullOrWhiteSpace(path))path=location.Text("RelativePath");
            var name=Path.GetFileName(path);if(string.IsNullOrWhiteSpace(name))continue;
            rows.Add(new(file.Int("ID"),name,string.Join(",",ShokoFileMatcher.LinkedEpisodes(file)),path));
        }
        // Sort digit runs by value without parsing potentially large numbers.
        string Key(string name)=>Regex.Replace(name,@"\d+",m=>m.Value.TrimStart('0').PadLeft(20,'0'));
        return rows.OrderBy(r=>Key(r.Name),StringComparer.OrdinalIgnoreCase).ThenBy(r=>r.Location,StringComparer.OrdinalIgnoreCase).ThenBy(r=>r.Id).ToArray();
    }
}
