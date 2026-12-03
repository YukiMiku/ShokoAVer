using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Data.Sqlite;
using ShokoAver.Core;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private static string LibraryKey(LibraryItem item) => item.Movie is null ? "shoko:"+item.Id : "jav:"+item.Movie.Path.ToUpperInvariant();
    private static CheckBox? SelectionCheckbox(DependencyObject? source)
    {
        while(source is not null){if(source is CheckBox check)return check;source=source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);}return null;
    }
    private void UpdateLibrarySelection(Partition p)
    {
        if(p.Remove is not null){p.Remove.IsEnabled=p.Items.SelectedItems.Count>0;p.Remove.Content=p.Items.SelectedItems.Count==0?"删除条目（保留文件）":$"删除所选 {p.Items.SelectedItems.Count} 项";}
    }
    private void AttachLibraryRemoval(Partition p)
    {
        p.Items.SelectionChanged+=(_,_)=>UpdateLibrarySelection(p);
        p.Items.PreviewMouseLeftButtonDown+=(_,e)=>
        {
            if(e.OriginalSource is DependencyObject source&&SelectionCheckbox(source) is not null&&ItemsControl.ContainerFromElement(p.Items,source) is ListBoxItem item){item.IsSelected=!item.IsSelected;e.Handled=true;}
        };
        p.Items.PreviewMouseRightButtonDown+=(_,e)=>
        {
            if(e.OriginalSource is DependencyObject source&&ItemsControl.ContainerFromElement(p.Items,source) is ListBoxItem item&&!item.IsSelected){p.Items.SelectedItems.Clear();item.IsSelected=true;}
        };
        var menu=new ContextMenu();menu.SetResourceReference(Control.BackgroundProperty,"Panel");menu.SetResourceReference(Control.ForegroundProperty,"Text");
        var remove=new MenuItem{Header="删除所选条目（保留文件）"};remove.Click+=(_,_)=>ConfirmLibraryRemoval(p);menu.Items.Add(remove);
        menu.Opened+=(_,_)=>{remove.IsEnabled=p.Items.SelectedItems.Count>0;remove.Header=$"删除所选 {p.Items.SelectedItems.Count} 项（保留文件）";};p.Items.ContextMenu=menu;
        p.Items.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Delete&&p.Items.SelectedItems.Count>0){e.Handled=true;ConfirmLibraryRemoval(p);}};
        UpdateLibrarySelection(p);
    }
    private void ConfirmLibraryRemoval(Partition p)
    {
        var selected=p.Items.SelectedItems.Cast<LibraryItem>().ToArray();if(selected.Length==0)return;
        if(operation is not null){status.Text="请等待当前任务完成后再删除。";return;}
        var anime=selected.Count(x=>x.Movie is null);var server=data.Settings.UseEmbedded?"本地 Shoko 副本":$"当前 Shoko：{shoko.Address.Host}:{shoko.Address.Port}";
        var window=Ui.Dialog(this,"删除媒体库条目 · 保留文件",new Grid(),850,600);
        var table=Ui.Table(("来源","Origin",155),("标题","Title",0));table.ItemsSource=selected;table.IsReadOnly=true;table.Height=300;
        var note=Ui.Text($"删除 {selected.Length} 项：Anime {anime} / JAV {selected.Length-anime}。\n移除收藏及相应的库内关联资料；磁盘影片、NFO 和封面保留。再次扫描相同目录可以重新入库。",14);
        window.Content=new Border{Padding=new Thickness(24),Child=Ui.Col(note,Ui.Text(anime>0?server:"本地 JAV 资料库",12,true),table,Ui.Wrap(Ui.Button("取消",window.Close),Ui.Button("确认删除条目",()=>{window.Close();Run("删除媒体库条目",async ct=>{var outcome=await RemoveLibraryItemsAsync(selected,ct);status.Text=$"已删除 {outcome.Removed} 项，失败 {outcome.Failed} 项；影片保留。";if(outcome.Failed>0)status.Text+=" 未完成的条目仍保留，可重试。";});})))};window.Show();
    }
    private string BackupBeforeLibraryRemoval(LibraryItem[] selected)
    {
        var root=Path.Combine(data.Root,"backups","library-removal-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));Directory.CreateDirectory(root);Bootstrap.ProtectDirectory(root);
        void Backup(string source,string name){using var input=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=source,Mode=SqliteOpenMode.ReadOnly,Pooling=false}.ToString());input.Open();using var output=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Path.Combine(root,name),Pooling=false}.ToString());output.Open();input.BackupDatabase(output);}
        if(selected.Any(x=>x.Movie is not null))Backup(Path.Combine(data.Root,"jav","openaver.db"),"openaver.db");
        if(selected.Any(x=>x.Movie is null)&&data.Settings.UseEmbedded)
        {
            var serviceRoot=Path.GetFullPath(data.Settings.DataRoot);
            if(!serviceRoot.StartsWith(Path.GetFullPath(data.Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!File.Exists(Path.Combine(serviceRoot,"shokoaver-managed.marker")))throw new InvalidOperationException("无法确认内置资料库路径，未执行删除。");
            Backup(Path.Combine(serviceRoot,"SQLite","JMMServer.db3"),"JMMServer.db3");
            File.Copy(Path.Combine(serviceRoot,"settings-server.json"),Path.Combine(root,"settings-server.json"));
        }
        Files.AtomicText(Path.Combine(root,"selected-items.json"),JsonSerializer.Serialize(selected.Select(x=>new{Key=LibraryKey(x),x.Title,Provider=x.Movie is null?"Shoko":"JAV"})),false);
        return root;
    }
    private async Task<(int Removed,int Failed)> RemoveLibraryItemsAsync(LibraryItem[] selected,CancellationToken ct)
    {
        if(selected.Length==0)return(0,0);selected=selected.DistinctBy(LibraryKey).ToArray();
        BackupBeforeLibraryRemoval(selected);var removed=0;var failed=0;
        await catalogGate.WaitAsync(ct);
        try
        {
            // JAV remains usable when Shoko is offline. Finish its local rows first.
            foreach(var item in selected.OrderBy(x=>x.Movie is null))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if(item.Movie is {} movie)javLibrary.RemoveRecords([movie.Path]);else await shoko.DeleteSeriesRecordAsync(item.Id,ct);
                    var key=LibraryKey(item);foreach(var partition in new[]{animation,jav}){partition.All.RemoveAll(x=>LibraryKey(x)==key);FilterLibrary(partition);}
                    if(item.Movie is null){if(catalog is not null)catalog=catalog with{Items=catalog.Items.Where(x=>x.Id!=item.Id).ToArray()};identities.Remove(item.Id);}
                    removed++;
                }
                catch(Exception e)when(e is ShokoApiException or HttpRequestException or IOException or InvalidOperationException or SqliteException){failed++;data.Log("删除媒体库条目：失败 "+e.GetType().Name);}
            }
        }
        finally{catalogGate.Release();UpdateLibrarySelection(animation);UpdateLibrarySelection(jav);}
        return(removed,failed);
    }
}
