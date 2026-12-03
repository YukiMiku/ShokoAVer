using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace ShokoAver.Desktop;

public sealed partial class MainWindow
{
    private readonly Dictionary<string, CheckBox> javFolderChecks = new(StringComparer.OrdinalIgnoreCase);
    private TextBlock javFolderSelection = null!;
    private Button removeSelectedJavFolders = null!;

    private void UpdateJavFolderSelection()
    {
        var count = javFolderChecks.Values.Count(c => c.IsChecked == true);
        javFolderSelection.Text = $"已选 {count} / {javFolderChecks.Count}";
        removeSelectedJavFolders.IsEnabled = count > 0;
    }

    private void SelectJavFolders(bool selected)
    {
        foreach (var check in javFolderChecks.Values) check.IsChecked = selected;
        UpdateJavFolderSelection();
    }

    private void RemoveSelectedJavFolders()
    {
        var selected = javFolderChecks.Where(p => p.Value.IsChecked == true).Select(p => p.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (selected.Count == 0) return;
        var window = Ui.Dialog(this, "批量移除 JAV 目录", new Grid(), 860, 560);
        var table = Ui.Table(("名称", "Name", 230), ("位置", "Path", 0));
        table.ItemsSource = selected.Select(p => new { Name = Path.GetFileName(p.TrimEnd(Path.DirectorySeparatorChar)), Path = p }).ToArray();
        table.IsReadOnly = true;
        table.Height = 310;
        var note = Ui.Text($"将移除 {selected.Count} 个资源目录配置。磁盘影片、NFO、封面及已有媒体库资料均保留。", 15);
        window.Content = new Border { Padding = new Thickness(24), Child = Ui.Col(note, table,
            Ui.Button("确认移除所选目录", () => Run("批量移除 JAV 目录", ct =>
            {
                ct.ThrowIfCancellationRequested();
                // Filter current settings so edits made after opening this preview are retained.
                var original = data.Settings.LibraryRoots;
                var remaining = original.Where(p => !selected.Contains(p)).ToArray();
                data.Settings.LibraryRoots = remaining;
                try { data.Save(); }
                catch { data.Settings.LibraryRoots = original; throw; }
                RefreshJavRoots();
                window.Close();
                status.Text = $"已移除 {original.Length - remaining.Length} 个 JAV 资源目录配置；影片与媒体库资料保留。";
                return Task.CompletedTask;
            }))) };
        window.Show();
    }
}
