using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using ShokoAver.Core;
using ShokoAver.Jav;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private Action? refreshJavQueue;
    private DataGrid? javQueue, javSearchResults;
    private ComboBox? javQueueMode;
    private TextBox? javSearchQuery, javTargetVideo;
    private Task javPreviewTask=Task.CompletedTask;
    private CancellationTokenSource? javPreviewCancellation;
    private readonly Dictionary<string,string> javQueueFailures=new(StringComparer.OrdinalIgnoreCase);
    private UIElement BuildJavScrape()
    {
        var query=Ui.Input("",280);query.Tag="番号、演员或片名关键词…";javSearchQuery=query;
        var sources=data.Settings.Sources.ToDictionary(x=>x,x=>new CheckBox{Content=x.ToUpperInvariant(),IsChecked=true});
        var results=Ui.Table(("番号","Number",100),("标题","Title",0),("来源","Source",85));results.SelectionMode=DataGridSelectionMode.Single;results.Height=112;javSearchResults=results;var resultsBox=new Expander{Header="搜索结果",Content=results,IsExpanded=false};
        var preview=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
        preview.Content=Ui.Text("选择本地文件后检索，或直接输入关键词；选中结果查看完整资料。",14,true);
        var video=Ui.Input("",350);javTargetVideo=video;var output=Ui.Input(data.Settings.OutputDirectory,350);
        var overwrite=new CheckBox{Content="覆盖已有资料（先备份）",IsChecked=data.Settings.Overwrite};var artwork=new CheckBox{Content="下载封面",IsChecked=data.Settings.DownloadArt};
        var targetLabel=Ui.Text("尚未选择本地文件",12,true);targetLabel.MaxHeight=36;
        string[] Order()=>sources.Where(x=>x.Value.IsChecked==true).Select(x=>x.Key).ToArray();
        void ClearResults(){javPreviewCancellation?.Cancel();results.ItemsSource=null;preview.Content=Ui.Text("点击「搜索」查找当前文件的资料。",14,true);}
        async Task Search(CancellationToken ct)
        {
            var input=query.Text.Trim();var order=Order();if(input.Length==0)throw new ArgumentException("未识别出番号，请输入番号或片名关键词。");if(order.Length==0)throw new ArgumentException("请至少选择一个来源。");
            ClearResults();var found=await engine.SearchAsync(input,order,Reporter(),ct);results.ItemsSource=found;foreach(var m in found)javLibrary.Remember(m);if(found.Count>0)results.SelectedIndex=0;resultsBox.Header=$"搜索结果（{found.Count}）";resultsBox.IsExpanded=found.Count>1;if(found.Count==0)preview.Content=Ui.Text("没有找到匹配资料，可修改关键词或切换来源后重试。",14,true);status.Text=$"检索到 {found.Count} 个结果。";
        }
        var files=Ui.Table(("文件","FileName",0),("番号","Number",100),("状态","State",110));files.SelectionMode=DataGridSelectionMode.Extended;javQueue=files;
        var choose=new DataGridTemplateColumn{Header="选",Width=40};var template=new DataTemplate();var factory=new FrameworkElementFactory(typeof(CheckBox));factory.SetBinding(CheckBox.IsCheckedProperty,new Binding("IsSelected"){RelativeSource=new RelativeSource(RelativeSourceMode.FindAncestor,typeof(DataGridRow),1),Mode=BindingMode.TwoWay});template.VisualTree=factory;choose.CellTemplate=template;files.Columns.Insert(0,choose);
        var rowStyle=new Style(typeof(DataGridRow));rowStyle.Setters.Add(new Setter(ToolTipProperty,new Binding("Path")));files.RowStyle=rowStyle;
        var mode=Ui.Choice("未匹配","缺资料 / 封面","全部文件","无番号","本次失败");javQueueMode=mode;var filter=Ui.Input("",210);filter.Tag="过滤文件名 / 番号…";var count=Ui.Text("",12,true);
        void Refresh()
        {
            var selected=files.SelectedItems.Cast<LocalMovie>().Select(m=>m.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var all=javLibrary.All();IEnumerable<LocalMovie> rows=all.Where(m=>mode.SelectedIndex switch{0=>m.NeedsMatch,1=>m.NeedsMatch||!m.HasNfo||!m.HasCover,3=>m.Number.Length==0,4=>javQueueFailures.ContainsKey(m.Path),_=>true});
            rows=rows.Where(m=>(m.FileName+" "+m.Number+" "+m.Title).Contains(filter.Text,StringComparison.OrdinalIgnoreCase));files.ItemsSource=rows.OrderBy(m=>m.Number,StringComparer.OrdinalIgnoreCase).ThenBy(m=>m.FileName,StringComparer.OrdinalIgnoreCase).ToArray();
            foreach(var m in files.Items.Cast<LocalMovie>().Where(m=>selected.Contains(m.Path)))files.SelectedItems.Add(m);
            count.Text=$"{files.Items.Count} 个文件 · 未匹配 {all.Count(m=>m.NeedsMatch)} / 共 {all.Count}";if(files.Items.Count>0)files.ScrollIntoView(files.Items[0]);
        }
        refreshJavQueue=Refresh;mode.SelectionChanged+=(_,_)=>Refresh();filter.TextChanged+=(_,_)=>Refresh();
        files.SelectionChanged+=(_,_)=>{if(files.SelectedItem is not LocalMovie m)return;video.Text=m.Path;query.Text=m.Number;targetLabel.Text="目标文件："+m.FileName;targetLabel.ToolTip=m.Path;ClearResults();if(javQueueFailures.TryGetValue(m.Path,out var reason))status.Text=reason;};
        files.MouseDoubleClick+=(_,e)=>{if(e.OriginalSource is DependencyObject node&&ItemsControl.ContainerFromElement(files,node) is DataGridRow)Run("查询本地影片",Search);};
        results.SelectionChanged+=(_,_)=>{if(results.SelectedItem is not JavMovie m)return;resultsBox.IsExpanded=false;javPreviewCancellation?.Cancel();javPreviewCancellation?.Dispose();javPreviewCancellation=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);var view=BuildJavPreview(m,out var cover,out var hint);preview.Content=view;javPreviewTask=LoadOnlineCoverAsync(cover,m,javPreviewCancellation.Token,hint);};
        var search=Ui.Button("搜索",()=>Run("在线刮削",Search));query.KeyDown+=(_,e)=>{if(e.Key==Key.Enter)Run("在线刮削",Search);};
        async Task WriteOne(JavMovie movie,string target,CancellationToken ct)
        {
            if(target.Length>0&&!File.Exists(target))throw new ArgumentException("所选影片不存在。");
            var written=await writer.WriteAsync(movie,target.Length>0?target:null,output.Text.Trim(),overwrite.IsChecked==true,data.Settings.TitleFormat,artwork.IsChecked==true,ct);
            javLibrary.Remember(movie);if(target.Length>0){javLibrary.Save(JavLibrary.Read(target));javLibrary.RememberArtwork(target,movie);javQueueFailures.Remove(target);}jav.Loaded=false;status.Text=written.Message;
        }
        var write=Ui.Button("匹配并写入选中结果",()=>{if(results.SelectedItem is not JavMovie m){status.Text="请先选择搜索结果。";return;}var target=video.Text.Trim();if(!Ui.Confirm(this,$"写入 {m.Number} 的资料：\n{(target.Length>0?target:output.Text)}\n影片不会改名。已有 NFO / 图片{(overwrite.IsChecked==true?"覆盖并备份":"保留")}。"))return;Run("写入刮削结果",async ct=>{await WriteOne(m,target,ct);Refresh();});});
        var batchLocal=Ui.Button("批量刮削选中文件",()=>
        {
            var selected=files.SelectedItems.Cast<LocalMovie>().ToArray();var order=Order();if(selected.Length==0){status.Text="请勾选待处理文件。";return;}if(order.Length==0){status.Text="请至少选择一个来源。";return;}
            if(!Ui.Confirm(this,$"为选中的 {selected.Length} 个本地文件按番号刮削，写入各自影片旁。\n已有资料{(overwrite.IsChecked==true?"覆盖并备份":"保留")}；无番号或离线文件列入失败项。\n影片不会移动或改名。"))return;
            Run("批量刮削本地文件",async ct=>{var done=0;foreach(var m in selected){ct.ThrowIfCancellationRequested();try{if(m.Number.Length==0||!File.Exists(m.Path)){javQueueFailures[m.Path]="缺少番号或文件离线，请修正后重试。";continue;}var found=(await engine.SearchAsync(m.Number,order,Reporter(),ct)).FirstOrDefault();if(found is null){javQueueFailures[m.Path]="没有匹配结果，请修改关键词。";continue;}await WriteOne(found,m.Path,ct);done++;}catch(Exception e)when(e is JavSourceException or HttpRequestException or IOException or ArgumentException or InvalidOperationException){javQueueFailures[m.Path]="资料或图片未写入完成，可选择文件重试。";}}Refresh();status.Text=$"完成 {done} / {selected.Length}；失败 {selected.Count(m=>javQueueFailures.ContainsKey(m.Path))}，可切到「本次失败」重试。";});
        });
        files.SelectionChanged+=(_,_)=>batchLocal.IsEnabled=files.SelectedItems.Count>0;batchLocal.IsEnabled=false;
        var left=new DockPanel();var leftHead=Ui.Col(Ui.Text("1  本地文件",20),Ui.Wrap(Ui.Button("扫描资源库",()=>Run("扫描 JAV 目录",async ct=>{await javLibrary.ScanAsync(data.Settings.LibraryRoots,Reporter(),ct);jav.Loaded=false;Refresh();})),Ui.Button("刷新列表",Refresh)),Ui.Wrap(mode,filter),count);DockPanel.SetDock(leftHead,Dock.Top);left.Children.Add(leftHead);
        var leftFoot=Ui.Wrap(Ui.Button("全选",()=>files.SelectAll()),Ui.Button("清空选择",()=>files.UnselectAll()),batchLocal);DockPanel.SetDock(leftFoot,Dock.Bottom);left.Children.Add(leftFoot);left.Children.Add(files);
        var right=new DockPanel();var rightHead=Ui.Col(Ui.Text("2  检索与资料预览",20),Ui.Wrap(query,search,Ui.Button("历史",()=>{results.ItemsSource=javLibrary.History();resultsBox.Header="历史记录";resultsBox.IsExpanded=true;})),Ui.Wrap(sources.Values.ToArray()),resultsBox);DockPanel.SetDock(rightHead,Dock.Top);right.Children.Add(rightHead);
        var settings=Ui.Col(Ui.Text("影片路径（留空则写入输出目录）",12,true),Ui.Wrap(video,Ui.Button("选择影片",()=>{var p=Ui.PickFile(this,"影片|*.mkv;*.mp4;*.avi;*.ts;*.mov;*.m4v;*.wmv;*.webm");if(p is not null){video.Text=p;query.Text=JavLibrary.FindNumber(Path.GetFileName(p));targetLabel.Text="目标文件："+Path.GetFileName(p);ClearResults();}}),Ui.Button("清除",()=>{video.Clear();targetLabel.Text="写入输出目录";})),Ui.Text("输出目录",12,true),output);
        var manual=Ui.Input("",350);manual.AcceptsReturn=true;manual.Height=75;manual.ToolTip="每行一个番号";settings.Children.Add(Ui.Text("按番号批量导出（不关联本地文件）",14));settings.Children.Add(manual);
        settings.Children.Add(Ui.Button("批量导出番号",()=>{var inputs=manual.Text.Split(['\r','\n'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();if(inputs.Length==0)return;if(!Ui.Confirm(this,$"将 {inputs.Length} 个番号的资料写入：\n{output.Text}\n已有资料{(overwrite.IsChecked==true?"覆盖并备份":"保留")}。"))return;Run("批量导出",async ct=>{var failed=new List<string>();foreach(var n in inputs){ct.ThrowIfCancellationRequested();try{var m=(await engine.SearchAsync(n,Order(),Reporter(),ct)).FirstOrDefault();if(m is null){failed.Add(n);continue;}await WriteOne(m,"",ct);}catch(Exception e)when(e is JavSourceException or HttpRequestException or IOException or ArgumentException or InvalidOperationException){failed.Add(n);}}Files.AtomicText(Path.Combine(data.Root,"jav","last-failed.txt"),string.Join(Environment.NewLine,failed),true);status.Text=$"导出完成 {inputs.Length-failed.Count} / {inputs.Length}";});}));
        settings.Children.Add(Ui.Button("载入失败番号",()=>{var f=Path.Combine(data.Root,"jav","last-failed.txt");if(File.Exists(f))manual.Text=File.ReadAllText(f);}));
        var footer=Ui.Col(targetLabel,Ui.Wrap(overwrite,artwork,write),Ui.Button("写入位置与批量导出…",()=>{var scroll=Ui.Scroll(settings);var dialog=Ui.Dialog(this,"JAV 写入位置与批量导出",scroll,850,600);try{dialog.ShowDialog();}finally{scroll.Content=null;}}));DockPanel.SetDock(footer,Dock.Bottom);right.Children.Add(footer);right.Children.Add(preview);
        var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(.43,GridUnitType.Star)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(.57,GridUnitType.Star)});
        var leftCard=Ui.Card(left);leftCard.Padding=new Thickness(14);var rightCard=Ui.Card(right);rightCard.Padding=new Thickness(14);rightCard.Margin=new Thickness(16,0,0,16);Grid.SetColumn(rightCard,1);grid.Children.Add(leftCard);grid.Children.Add(rightCard);Refresh();return grid;
    }
    private UIElement BuildJavPreview(JavMovie movie,out Image cover,out TextBlock hint)
    {
        cover=new Image{Height=210,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Top,Tag="jav-preview-cover"};hint=Ui.Text(movie.Cover is null?"来源未提供封面":"正在加载封面…",12,true);hint.Tag="jav-cover-status";
        var title=Ui.Text(JavLibrary.DisplayTitle(movie.Title,movie.Number),18);title.MaxHeight=70;title.TextTrimming=TextTrimming.CharacterEllipsis;title.ToolTip=title.Text;
        string Value(string s)=>string.IsNullOrWhiteSpace(s)?"暂无":s;
        var info=Ui.Col(Ui.Text(movie.Number+" · "+movie.Source.ToUpperInvariant(),13,true),Ui.Text("演员："+Value(string.Join(" / ",movie.Actors)),13),Ui.Text("片商："+Value(movie.Maker)+"\n发行："+Value(movie.Date)+"\n时长："+(movie.DurationMinutes?.ToString()??"暂无")+" 分钟",13),Ui.Text("导演："+Value(movie.Director)+"\n系列："+Value(movie.Series)+"\n发行商："+Value(movie.Label),13),Ui.Text("评分："+(movie.Rating is {} r?(r*2).ToString("F1")+" / 10":"暂无"),13));info.Margin=new Thickness(16,0,0,0);
        var upper=new Grid();upper.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(.45,GridUnitType.Star)});upper.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(.55,GridUnitType.Star)});upper.Children.Add(Ui.Col(cover,hint));Grid.SetColumn(info,1);upper.Children.Add(info);
        var body=Ui.Col(title,upper,Ui.Text("简介",16),Ui.Text(Value(movie.Description),13),Ui.Text("标签："+Value(string.Join(" · ",movie.Tags)),12,true));
        if(movie.Cover is not null){var target=cover;var notice=hint;body.Children.Add(Ui.Button("重试封面",()=>javPreviewTask=LoadOnlineCoverAsync(target,movie,lifetime.Token,notice)));}
        body.Tag="jav-preview-details";return Ui.Scroll(body);
    }
    private async Task LoadOnlineCoverAsync(Image image,JavMovie movie,CancellationToken ct,TextBlock? hint=null)
    {
        if(movie.Cover is null)return;
        try
        {
            if(movie.Cover.IsFile){image.Source=Ui.Bitmap(movie.Cover.LocalPath);if(hint is not null)hint.Text=image.Source is null?"本地封面无法读取":"";return;}
            var key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(movie.Source+"|"+movie.Cover.AbsoluteUri)));
            var cache=Path.Combine(data.Root,"cache","jav",key+".jpg");var bitmap=Ui.Bitmap(cache);
            if(bitmap is null){var bytes=await writer.DownloadJpegAsync(movie.Cover,ct,JavWriter.CoverReferer(movie));ct.ThrowIfCancellationRequested();Files.AtomicBytes(cache,bytes,true);bitmap=Ui.Bitmap(cache);}
            ct.ThrowIfCancellationRequested();image.Source=bitmap;if(hint is not null)hint.Text=bitmap is null?"封面无法解码":"";
        }
        catch(OperationCanceledException){}
        catch(Exception e)when(e is HttpRequestException or IOException or InvalidOperationException or JavSourceException){if(hint is not null)hint.Text="封面加载失败，请检查代理或重新选择结果重试。";data.Log("封面预览：暂不可用 "+e.GetType().Name);}
    }
}


