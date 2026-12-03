using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using ShokoAver.Core;

namespace ShokoAver.Desktop;

public sealed partial class MainWindow
{
    private string[] KodiRootPaths() => kodiRoots.Text.Split(['\r', '\n'],
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private async Task ReadKodiRootsAsync(CancellationToken ct)
    {
        var rows = await shoko.AllAsync("ImportFolder", ct);
        var paths = rows.Select(f => f.Text("Path").Trim()).Where(p => p.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        kodiRoots.Text = string.Join(Environment.NewLine, paths);
        kodiRoots.ScrollToHome();
        status.Text = $"已从 Shoko 读取 {paths.Length} 个目录；点击“编辑目录”查看完整清单并调整本次处理范围。";
    }

    private Window BuildKodiRootEditor()
    {
        var original = kodiRoots.Text;
        var paths = new ObservableCollection<string>(KodiRootPaths());
        var window = Ui.Dialog(this, "编辑 Kodi 处理目录", new Grid(), 960, 660);
        var list = new ListBox { ItemsSource = paths, SelectionMode = SelectionMode.Extended,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 8, 0, 12) };
        ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Auto);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
        var count = Ui.Text("", 13, true);
        var remove = Ui.Button("移除所选", () =>
        {
            foreach (var path in list.SelectedItems.Cast<string>().ToArray()) paths.Remove(path);
        });
        void Update()
        {
            count.Text = $"共 {paths.Count} 个目录 · 已选 {list.SelectedItems.Count} 个";
            remove.IsEnabled = list.SelectedItems.Count > 0;
        }
        paths.CollectionChanged += (_, _) => Update();
        list.SelectionChanged += (_, _) => Update();
        var header = Ui.Col(Ui.Text("本次 Kodi 处理范围", 23),
            Ui.Text("这里列出全部目录，可多选移除。仅调整 Kodi 处理范围，不删除磁盘文件或 Shoko 资源目录。", 13, true),
            Ui.Wrap(Ui.Button("添加目录", () =>
            {
                var path = Ui.PickFolder(window);
                if (path is not null && !paths.Contains(path, StringComparer.OrdinalIgnoreCase)) paths.Add(path);
            }), Ui.Button("全选", list.SelectAll), Ui.Button("取消选择", list.UnselectAll), remove), count);
        var note = Ui.Text("保存后请重新生成计划；取消或关闭窗口会放弃本次修改。", 12, true);
        var footer = Ui.Col(note, Ui.Wrap(Ui.Button("保存目录清单", () =>
        {
            if (kodiRoots.Text != original)
            {
                note.Text = "主页面的目录已发生变化。请取消并重新打开编辑窗口，避免覆盖新的清单。";
                return;
            }
            kodiRoots.Text = string.Join(Environment.NewLine, paths);
            kodiRoots.ScrollToHome();
            status.Text = $"Kodi 处理范围已更新：{paths.Count} 个目录；请重新生成计划。";
            window.Close();
        }), Ui.Button("取消", window.Close)));
        var body = new DockPanel { Margin = new Thickness(24) };
        DockPanel.SetDock(header, Dock.Top); body.Children.Add(header);
        DockPanel.SetDock(footer, Dock.Bottom); body.Children.Add(footer);
        body.Children.Add(list); window.Content = body; Update();
        return window;
    }
}
