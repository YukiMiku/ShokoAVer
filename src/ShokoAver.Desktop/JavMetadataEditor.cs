using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using ShokoAver.Core;
using ShokoAver.Jav;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private void EditJavMetadata(LibraryItem item)
    {
        if(item.Movie is not {} local)return;
        var source=local.Metadata??new JavMovie(local.Number,local.Number,local.Title,local.Actors.Split(" / ",StringSplitOptions.RemoveEmptyEntries),local.Maker,local.Date,null,"",[],null,"manual");
        var form=new StackPanel();var fields=new Dictionary<string,TextBox>();
        void Field(string name,string value,bool multiline=false){form.Children.Add(Ui.Text(name,13,true));var box=new TextBox{Text=value,HorizontalAlignment=HorizontalAlignment.Stretch,AcceptsReturn=multiline,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MinHeight=multiline?130:40,MaxHeight=multiline?220:80};fields[name]=box;form.Children.Add(box);}
        form.Children.Add(Ui.Text("标题与番号独立保存。默认只改本地资料库；重新扫描会保留你的手动资料。",13,true));
        Field("标题",local.Title);Field("番号",local.Number);Field("简介",source.Description,true);Field("演员（每行一个）",string.Join(Environment.NewLine,source.Actors),true);Field("片商",source.Maker);Field("导演",source.Director);Field("发行商",source.Label);Field("系列",source.Series);Field("发行日期",source.Date);Field("时长（分钟）",source.DurationMinutes?.ToString()??"");Field("评分（0–10）",source.Rating is {} r?(r*2).ToString("0.0",CultureInfo.InvariantCulture):"");Field("标签（每行一个）",string.Join(Environment.NewLine,source.Tags),true);
        var sync=new CheckBox{Content="同时更新同名 NFO（已有文件先备份）",IsChecked=false};form.Children.Add(sync);var error=Ui.Text("",12,true);form.Children.Add(error);
        var dialog=Ui.Dialog(this,"编辑 JAV 作品资料",new Grid(),850,780);var layout=new DockPanel();
        var save=Ui.Button("保存资料",()=>{});save.Click+=async(_,_)=>
        {
            if(operation is not null){error.Text="请等待当前任务完成后再保存。";return;}
            try
            {
                string T(string name)=>fields[name].Text.Trim();string[] Lines(string name)=>T(name).Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Distinct().ToArray();
                if(T("标题").Length==0)throw new ArgumentException("标题不能为空。");
                int? duration=null;double? rating=null;
                if(T("时长（分钟）").Length>0){if(!int.TryParse(T("时长（分钟）"),out var d)||d<=0)throw new ArgumentException("时长应为正整数。");duration=d;}
                if(T("评分（0–10）").Length>0){if(!double.TryParse(T("评分（0–10）"),NumberStyles.Float,CultureInfo.InvariantCulture,out var r)||!double.IsFinite(r)||r<0||r>10)throw new ArgumentException("评分应在 0–10 之间。");rating=r/2;}
                var updated=source with{Title=T("标题"),Number=T("番号"),Description=T("简介"),Actors=Lines("演员（每行一个）"),Maker=T("片商"),Director=T("导演"),Label=T("发行商"),Series=T("系列"),Date=T("发行日期"),Tags=Lines("标签（每行一个）"),DurationMinutes=duration,Rating=rating};
                if(sync.IsChecked==true&&!Ui.Confirm(dialog,"将更新影片旁同名 NFO，已有 NFO 先备份。影片文件不会改名。"))return;
                save.IsEnabled=false;javLibrary.Backup(Path.Combine(data.Root,"backups","jav-edit-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db"));
                if(sync.IsChecked==true){if(!File.Exists(local.Path))throw new IOException("影片离线，无法写入 NFO。");await writer.WriteAsync(updated,local.Path,data.Settings.OutputDirectory,true,"{title}",false,lifetime.Token);javLibrary.Save(JavLibrary.Read(local.Path));}
                var changed=javLibrary.SaveMetadata(local.Path,updated);jav.Loaded=false;
                var refreshed=new LibraryItem{Title=changed.Title,Subtitle=changed.Number+" · "+changed.State,Search=changed.Title+" "+changed.Number+" "+changed.Actors,Date=changed.Date,Movie=changed,Audience=Audience.Adult,Image=Ui.Bitmap(changed.Poster)};
                var index=jav.All.FindIndex(m=>m.Movie?.Path.Equals(local.Path,StringComparison.OrdinalIgnoreCase)==true);if(index>=0)jav.All[index]=refreshed;FilterLibrary(jav);refreshJavQueue?.Invoke();dialog.Close();await ShowLibraryDetailAsync(jav,refreshed,lifetime.Token);status.Text="JAV 资料已保存；影片文件名保持不变。";
            }
            catch(Exception e)when(e is ArgumentException or IOException or UnauthorizedAccessException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException){error.Text=e is ArgumentException?e.Message:"保存失败，资料编辑窗口已保留，请检查目录权限。";}
            finally{save.IsEnabled=true;}
        };
        var buttons=Ui.Wrap(save,Ui.Button("取消",dialog.Close));DockPanel.SetDock(buttons,Dock.Bottom);layout.Children.Add(buttons);layout.Children.Add(Ui.Scroll(form));dialog.Content=new Border{Padding=new Thickness(24),Child=layout};dialog.ShowDialog();
    }
}
