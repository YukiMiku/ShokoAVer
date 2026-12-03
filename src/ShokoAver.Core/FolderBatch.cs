namespace ShokoAver.Core;

public sealed record FolderCandidate(string Name, string Path, string Status, string Note);
public sealed record FolderChange(int Id, string Path, bool Success, string Note);

public sealed class FolderBatch(ShokoClient client)
{
    public static FolderCandidate[] Plan(IEnumerable<string> paths, IEnumerable<string> existing)
    {
        var known = existing.Select(Normalize).ToList(); var result = new List<FolderCandidate>();
        foreach (var line in paths.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            string path;
            try { path = Normalize(line.Trim().Trim('"')); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { result.Add(new("", line, "ERROR", "目录路径无效")); continue; }
            var name = System.IO.Path.GetFileName(path); if (name.Length == 0) name = path;
            if (!Directory.Exists(path)) { result.Add(new(name, path, "ERROR", "目录不存在或不可访问")); continue; }
            if (known.Any(p => p.Equals(path, StringComparison.OrdinalIgnoreCase))) { result.Add(new(name, path, "SKIP", "已经添加或列表内重复")); continue; }
            if (known.Any(p => Inside(path, p) || Inside(p, path))) { result.Add(new(name, path, "SKIP", "与已有或待添加目录存在父子关系，请保留一层")); continue; }
            known.Add(path); result.Add(new(name, path, "ADD", "只添加目录，等待选择身份；不扫描"));
        }
        return result.ToArray();
    }
    private static string Normalize(string path)
    {
        if (!System.IO.Path.IsPathFullyQualified(path)) throw new ArgumentException("请输入绝对路径。");
        return System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path));
    }
    private static bool Inside(string path, string parent) => path.StartsWith(parent.TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    public async Task<FolderChange[]> AddAsync(IEnumerable<string> paths, IProgress<string>? progress, CancellationToken ct)
    {
        var current = await client.AllAsync("ImportFolder", ct); var plan = Plan(paths, current.Select(f => f.Text("Path")));
        if (plan.Any(p => p.Status == "ERROR")) throw new ArgumentException("部分目录无效，请修改后重新预览。");
        var settings = await client.SendAsync("Settings", ct: ct); var renamer = settings.At("Plugins", "Renamer");
        if (renamer.ValueKind != System.Text.Json.JsonValueKind.Object || new[] { "MoveOnImport", "RelocateOnImport", "RenameOnImport" }.Any(k => renamer.At(k).ValueKind != System.Text.Json.JsonValueKind.False)) throw new InvalidOperationException("请先关闭服务的自动移动、重定位和改名。");
        var result = new List<FolderChange>();
        foreach (var row in plan.Where(p => p.Status == "ADD"))
        {
            ct.ThrowIfCancellationRequested(); int id = 0;
            try
            {
                var created = await client.SendAsync("ImportFolder", HttpMethod.Post, new { row.Name, row.Path, Size = 0, WatchForNewFiles = false, DropFolderType = "None" }, ct); id = created.Int("ID");
                if (id <= 0) throw new InvalidOperationException("服务未返回目录 ID。");
                await client.SendAsync($"ImportFolder/{id}/Identity/Pending", HttpMethod.Post, ct: ct);
                result.Add(new(id, row.Path, true, "已添加，等待选择身份"));
            }
            catch (Exception e) when (e is ShokoApiException or HttpRequestException or InvalidOperationException or OperationCanceledException)
            {
                var note = "添加失败，可重试";
                if (id > 0) { using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(15)); try { await RemoveOneAsync(id, cleanup.Token); } catch { note = "目录已创建但身份待定设置失败，请检查后移除或设置身份"; } }
                if (e is OperationCanceledException) throw;
                result.Add(new(id, row.Path, false, note));
            }
            progress?.Report($"已处理 {result.Count} / {plan.Count(p => p.Status == "ADD")} 个目录");
        }
        return result.ToArray();
    }
    public async Task<FolderChange[]> RemoveAsync(IEnumerable<int> ids, IProgress<string>? progress, CancellationToken ct)
    {
        var selected = ids.Distinct().ToArray(); if (selected.Any(id => id <= 0)) throw new ArgumentException("目录 ID 无效。");
        var current = (await client.AllAsync("ImportFolder", ct)).ToDictionary(f => f.Int("ID")); var result = new List<FolderChange>();
        foreach (var id in selected)
        {
            ct.ThrowIfCancellationRequested();
            if (!current.TryGetValue(id, out var folder)) { result.Add(new(id, "", true, "目录已移除")); continue; }
            try { await RemoveOneAsync(id, ct); result.Add(new(id, folder.Text("Path"), true, "已移除目录记录，影片和资料保留")); }
            catch (Exception e) when (e is ShokoApiException or HttpRequestException) { result.Add(new(id, folder.Text("Path"), false, "移除失败，可重试")); }
            progress?.Report($"已处理 {result.Count} / {selected.Length} 个目录");
        }
        return result.ToArray();
    }
    private Task<System.Text.Json.JsonElement> RemoveOneAsync(int id, CancellationToken ct) => client.SendAsync($"ImportFolder/{id}?removeRecords=false&updateMyList=false", HttpMethod.Delete, ct: ct);
}
