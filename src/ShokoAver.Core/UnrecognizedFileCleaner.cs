namespace ShokoAver.Core;

public sealed class UnrecognizedFileCleaner(ShokoClient client)
{
    public async Task<int> RemoveAsync(IEnumerable<int> visibleIds,Action<int> removed,IProgress<string>? progress,CancellationToken ct)
    {
        var ids=visibleIds.Distinct().ToArray();
        if(ids.Any(id=>id<=0))throw new ArgumentException("文件记录 ID 无效。");
        var eligible=(await client.AllAsync("File?include_only=Unrecognized&include=XRefs",ct)).Select(f=>f.Int("ID")).ToHashSet();
        var skipped=0;
        foreach(var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            if(!eligible.Contains(id)){skipped++;continue;}
            try{
                var file=await client.SendAsync($"File/{id}?include=XRefs",ct:ct);
                if(ShokoFileMatcher.LinkedEpisodes(file).Length>0){skipped++;continue;}
                progress?.Report($"移除未识别记录 #{id}（保留磁盘文件）…");
                // D's dedicated record-only endpoint never deletes disk files or folders.
                await client.SendAsync($"File/{id}/Record",HttpMethod.Delete,ct:ct);
            }catch(ShokoApiException ex)when(ex.Status==404){ }
            removed(id);
        }
        return skipped;
    }
}
