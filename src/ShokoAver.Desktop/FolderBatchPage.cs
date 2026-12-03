using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ShokoAver.Core;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private readonly Dictionary<int, CheckBox> folderChecks = new();
    private readonly Dictionary<int, FolderRow> folderRows = new();
    private TextBlock folderSelection = null!;
    private Button scanSelectedFolders = null!;
    private readonly Dictionary<int, string> folderScanNotes = new();
    private void UpdateFolderSelection()
    {
        var count = folderChecks.Values.Count(c => c.IsChecked == true);
        folderSelection.Text = $"已选 {count} / {folderChecks.Count}";
        if (scanSelectedFolders is not null) scanSelectedFolders.IsEnabled = count > 0;
    }
    private void SelectFolders(bool selected) { foreach (var check in folderChecks.Values) check.IsChecked = selected; UpdateFolderSelection(); }
    private void BatchAddFolders() => OpenFolderBatch(false);
    private void BatchAddJavFolders() => OpenFolderBatch(true);
    private void OpenFolderBatch(bool isJav)
    {
        var label = isJav ? "JAV" : "Anime";
        var paths = Ui.Input("", 780); paths.AcceptsReturn = true; paths.Height = 145; paths.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        var table = Ui.Table(("状态", "Status", 70), ("目录", "Path", 0), ("说明", "Note", 290)); table.IsReadOnly = true; table.Height = 230;
        var note = Ui.Text("每行一个完整目录路径。父目录与子目录只添加其中一层。", 12, true);
        var window = Ui.Dialog(this, $"批量添加 {label} 目录", new Grid(), 940, 720);
        string previewText = ""; FolderCandidate[] plan = [];
        FolderCandidate[] Plan(IEnumerable<string> existing) => FolderBatch.Plan(paths.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries), existing)
            .Select(p => isJav && p.Status == "ADD" ? p with { Note = "只添加目录；稍后点击扫描读取影片" } : p).ToArray();
        var save = Ui.Button("添加预览中的目录", () => Run($"批量添加 {label} 目录", async ct =>
        {
            if (previewText != paths.Text || plan.Length == 0) throw new InvalidOperationException("请先预览当前列表。");
            if (plan.Any(p => p.Status == "ERROR")) throw new ArgumentException("请修正无效目录后重新预览。");
            if (isJav)
            {
                // Recheck against live settings: another editor may have changed the roots since preview.
                plan = Plan(data.Settings.LibraryRoots); table.ItemsSource = plan;
                if (plan.Any(p => p.Status == "ERROR")) throw new ArgumentException("目录状态已变化，请修正后重新预览。");
                var added = plan.Where(p => p.Status == "ADD").Select(p => p.Path).ToArray();
                if (added.Length == 0) { note.Text = "没有需要添加的新目录。"; return; }
                if (!Ui.Confirm(window, $"添加 {added.Length} 个 JAV 目录？\n此次只保存目录列表，不扫描、不移动或改名。")) return;
                ct.ThrowIfCancellationRequested(); var original = data.Settings.LibraryRoots;
                data.Settings.LibraryRoots = original.Concat(added).ToArray();
                try { data.Save(); } catch { data.Settings.LibraryRoots = original; throw; }
                table.ItemsSource = plan.Select(p => p.Status == "ADD" ? p with { Status = "DONE", Note = "已添加，尚未扫描" } : p).ToArray();
                RefreshJavRoots(); previewText = "";
                note.Text = $"已添加 {added.Length} 个目录。关闭此窗口后可逐个扫描，或点击扫描全部。";
                status.Text = $"已添加 {added.Length} 个 JAV 资源目录；尚未扫描。";
                return;
            }
            if (!plan.Any(p => p.Status == "ADD")) { note.Text = "没有需要添加的新目录。"; return; }
            if (!Ui.Confirm(window, $"添加 {plan.Count(p => p.Status == "ADD")} 个目录？\n目录等待选择身份；此次不会扫描、移动或改名。")) return;
            try { var result = await new FolderBatch(shoko).AddAsync(plan.Where(p => p.Status == "ADD").Select(p => p.Path), Reporter(), ct); table.ItemsSource = result.Select(r => new FolderCandidate("", r.Path, r.Success ? "DONE" : "ERROR", r.Note)).ToArray(); note.Text = $"已添加 {result.Count(r => r.Success)} 个，失败 {result.Count(r => !r.Success)} 个。可以关闭此窗口后逐个设置身份。"; previewText = ""; }
            finally { await LoadFoldersAsync(CancellationToken.None); }
        }));
        save.IsEnabled = false;
        paths.TextChanged += (_, _) => { save.IsEnabled = false; previewText = ""; note.Text = "目录列表已更改，请重新预览。"; };
        void Append(IEnumerable<string> added) { paths.Text = string.Join(Environment.NewLine, paths.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Concat(added).Distinct(StringComparer.OrdinalIgnoreCase)); }
        window.Content = new Border { Padding = new Thickness(24), Child = Ui.Scroll(Ui.Col(Ui.Text($"批量添加 {label} 媒体目录", 23), Ui.Wrap(
            Ui.Button("多选目录", () => { var dialog = new OpenFolderDialog { Multiselect = true, Title = "选择多个媒体目录" }; if (dialog.ShowDialog(window) == true) Append(dialog.FolderNames); }),
            Ui.Button("从父目录列出子目录", () => { var parent = Ui.PickFolder(window); if (parent is not null) Run("列出子目录", _ => { Append(Directory.GetDirectories(parent).Where(p => (File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0)); return Task.CompletedTask; }); })), paths, note,
            Ui.Button("预览添加清单", () => Run("预览目录", async ct => {
                var existing = isJav ? data.Settings.LibraryRoots : (await shoko.AllAsync("ImportFolder", ct)).Select(f => f.Text("Path")).ToArray();
                plan = Plan(existing); table.ItemsSource = plan; previewText = paths.Text;
                save.IsEnabled = plan.Any(p => p.Status == "ADD") && !plan.Any(p => p.Status == "ERROR");
                note.Text = $"待添加 {plan.Count(p => p.Status == "ADD")} · 跳过 {plan.Count(p => p.Status == "SKIP")} · 无效 {plan.Count(p => p.Status == "ERROR")}";
            })), table, save)) }; window.Show();
    }
    private void ScanSelectedFolders()
    {
        var selected = folderChecks.Where(p => p.Value.IsChecked == true).Select(p => folderRows[p.Key]).ToArray();
        if (selected.Length == 0) return;
        if (!Ui.Confirm(this, $"扫描所选 {selected.Length} 个 Anime 目录？\n只处理勾选目录。等待身份或不可访问的目录会跳过。\n识别在后台继续，不移动或改名影片。")) return;
        Run("提交所选目录扫描", async ct =>
        {
            await VerifySafeImportAsync(ct);
            var submitted = 0; var skipped = 0; var failed = 0;
            foreach (var f in selected) folderScanNotes.Remove(f.Id);
            try
            {
                foreach (var selectedFolder in selected)
                {
                    ct.ThrowIfCancellationRequested();
                    status.Text = $"正在提交扫描 {submitted + skipped + failed + 1} / {selected.Length}：{selectedFolder.Name}";
                    try
                    {
                        var current = await shoko.SendAsync($"ImportFolder/{selectedFolder.Id}", ct: ct);
                        if (current.Int("IdentityState") == 1)
                        { folderScanNotes[selectedFolder.Id] = "已跳过：请先确认作品身份。"; skipped++; continue; }
                        if (data.Settings.UseEmbedded && !Directory.Exists(current.Text("Path")))
                        { folderScanNotes[selectedFolder.Id] = "已跳过：目录不存在或暂不可访问，请检查磁盘连接。"; skipped++; continue; }
                        await ScanAnimeFolderAsync(selectedFolder.Id,ct);
                        folderScanNotes[selectedFolder.Id] = "扫描请求已提交；后台识别仍可能继续，可刷新媒体库或未识别文件。"; submitted++;
                    }
                    catch (ShokoApiException e) { folderScanNotes[selectedFolder.Id] = $"提交失败：HTTP {e.Status}"; failed++; }
                    catch (HttpRequestException) { folderScanNotes[selectedFolder.Id] = "提交失败：无法连接本地服务。"; failed++; }
                }
            }
            finally
            {
                foreach (var f in selected) if (folderScanNotes.TryGetValue(f.Id, out var outcome)) data.Log($"目录 #{f.Id}：{outcome}");
                status.Text = $"扫描请求：已提交 {submitted} · 跳过 {skipped} · 失败 {failed} · 未处理 {selected.Length - submitted - skipped - failed}；后台识别可能仍在继续。";
                await LoadFoldersAsync(CancellationToken.None);
            }
        });
    }
    private void RemoveSelectedFolders()
    {
        var selected = folderChecks.Where(p => p.Value.IsChecked == true).Select(p => folderRows[p.Key]).ToArray();
        if (selected.Length == 0) { status.Text = "请先勾选要移除的目录。"; return; }
        var window = Ui.Dialog(this, "批量移除 Anime 目录", new Grid(), 860, 560);
        var table = Ui.Table(("名称", "Name", 230), ("位置", "Path", 0)); table.ItemsSource = selected; table.IsReadOnly = true; table.Height = 310;
        var note = Ui.Text($"将移除 {selected.Length} 个导入目录记录。磁盘影片、系列资料和文件记录保留。", 15);
        window.Content = new Border { Padding = new Thickness(24), Child = Ui.Col(note, table, Ui.Button("确认移除所选目录", () => Run("批量移除 Anime 目录", async ct =>
        {
            try
            {
                var result = await new FolderBatch(shoko).RemoveAsync(selected.Select(f => f.Id), Reporter(), ct);
                foreach (var row in result.Where(r => r.Success)) data.Settings.PlaybackRoots.Remove(row.Id); data.Save();
                note.Text = $"已移除 {result.Count(r => r.Success)} 个，失败 {result.Count(r => !r.Success)} 个。影片保留。";
                table.ItemsSource = selected.Where(f => result.Any(r => r.Id == f.Id && !r.Success)).ToArray();
                if (result.All(r => r.Success)) window.Close();
            }
            finally { await LoadFoldersAsync(CancellationToken.None); }
        }))) }; window.Show();
    }
}
