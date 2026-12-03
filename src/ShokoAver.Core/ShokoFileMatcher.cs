using System.Text.Json;

namespace ShokoAver.Core;
public sealed record FileEpisodeMatch(int FileId,int[] EpisodeIds);
public sealed class ShokoFileMatcher(ShokoClient client)
{
    public static int[] LinkedEpisodes(JsonElement file)=>file.At("SeriesIDs").Rows().SelectMany(s=>s.At("EpisodeIDs").Rows()).Select(e=>e.Int("ID")).Where(id=>id>0).Distinct().Order().ToArray();
    public static FileEpisodeMatch[] Validate(IEnumerable<FileEpisodeMatch> input)
    {
        var rows=input.ToArray();if(rows.Length==0||rows.Any(r=>r.FileId<=0||r.EpisodeIds.Length==0||r.EpisodeIds.Any(id=>id<=0)))throw new ArgumentException("请为每个文件选择有效的 Shoko 分集。");
        return rows.GroupBy(r=>r.FileId).Select(g=>new FileEpisodeMatch(g.Key,g.SelectMany(r=>r.EpisodeIds).Distinct().Order().ToArray())).ToArray();
    }
    public async Task ApplyAsync(IEnumerable<FileEpisodeMatch> input,IProgress<string>? progress,CancellationToken ct)
    {
        var rows=Validate(input);
        // Preflight every identity before enqueueing any link jobs.
        foreach(var id in rows.SelectMany(r=>r.EpisodeIds).Distinct())await client.SendAsync($"Episode/{id}",ct:ct);
        foreach(var row in rows)await client.SendAsync($"File/{row.FileId}?include=XRefs",ct:ct);
        foreach(var row in rows)
        {
            ct.ThrowIfCancellationRequested();progress?.Report($"提交文件 #{row.FileId} 的分集匹配…");
            await client.SendAsync($"File/{row.FileId}/Link",HttpMethod.Post,new{EpisodeIDs=row.EpisodeIds},ct);
            var verified=false;
            for(var attempt=0;attempt<60;attempt++)
            {
                var linked=LinkedEpisodes(await client.SendAsync($"File/{row.FileId}?include=XRefs",ct:ct));
                if(row.EpisodeIds.All(linked.Contains)){verified=true;break;}
                await Task.Delay(500,ct);
            }
            if(!verified)throw new InvalidOperationException($"文件 #{row.FileId} 已提交队列，暂未核实完成。请刷新关联后再操作，勿重复提交。");
        }
    }
}
