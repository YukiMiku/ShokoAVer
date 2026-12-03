using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ShokoAver.Core;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private DataGrid matchingFiles=null!;
    private Button matchingRefresh=null!;
    private int matchingRawCount;
    private sealed record MatchCandidate(int Id,int AniDbId,string Title,string State);
    private sealed record MatchEpisode(int Id,int Number,string Name,string Type);
    private sealed record MatchPlanRow(int FileId,string File,string Episodes,FileEpisodeMatch Match);
    private UIElement BuildScrape()
    {
        var host=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};var anime=BuildAnimeMatching();UIElement? javPage=null;var adult=false;
        var toggle=Ui.Button("Anime  ⇄  JAV",()=>{});toggle.Width=170;toggle.Height=42;toggle.ToolTip="点击切换 Anime / JAV 刮削；Space / Enter 可操作。";
        void Show(){toggle.Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(adult?"#A73D55":"#237354"));toggle.Foreground=Brushes.White;toggle.Content=adult?"JAV  ●   / Anime":"● Anime   / JAV";host.Content=adult?javPage??=BuildJavScrape():anime;if(adult)refreshJavQueue?.Invoke();}
        toggle.Click+=(_,_)=>{adult=!adult;Show();};toggle.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));e.Handled=true;}};
        var header=new DockPanel{Margin=new Thickness(0,0,0,15)};DockPanel.SetDock(toggle,Dock.Right);header.Children.Add(toggle);header.Children.Add(Ui.PageHeader("在线刮削","选择本地文件 → 检索资料 → 核对并匹配","METADATA STUDIO"));
        var page=new DockPanel();DockPanel.SetDock(header,Dock.Top);page.Children.Add(header);page.Children.Add(host);Show();return page;
    }
    private UIElement BuildAnimeMatching()
    {
        var files=Ui.Table(("文件","Name",0),("当前分集 ID","Current",130));var fileMode=Ui.Choice("未识别文件","全部文件","手动匹配文件");var fileSearch=Ui.Input("",260);fileSearch.Tag="过滤文件名…";MatchFile[] allFiles=[];
        Button? clearUnrecognized=null;matchingFiles=files;var summary=Ui.Text("点击刷新读取本地文件。",12,true);
        void FilterFiles(){files.ItemsSource=allFiles.Where(f=>f.Name.Contains(fileSearch.Text,StringComparison.OrdinalIgnoreCase)).ToArray();summary.Text=$"显示 {files.Items.Count} 个文件 · 已略过 {matchingRawCount-allFiles.Length} 条无路径旧记录";if(clearUnrecognized is not null)clearUnrecognized.IsEnabled=fileMode.SelectedIndex==0&&files.Items.Count>0;if(files.Items.Count>0)files.ScrollIntoView(files.Items[0]);}fileSearch.TextChanged+=(_,_)=>FilterFiles();
        async Task Refresh(CancellationToken ct){var path="File?include=XRefs&include=AbsolutePaths"+(fileMode.SelectedIndex==0?"&include_only=Unrecognized":fileMode.SelectedIndex==2?"&include_only=ManualLinks":"");var response=await shoko.AllAsync(path,ct);matchingRawCount=response.Length;allFiles=MatchFileList.Create(response);FilterFiles();}
        fileMode.SelectionChanged+=(_,_)=>{if(clearUnrecognized is not null)clearUnrecognized.IsEnabled=false;if(ready)Run("读取文件",Refresh);};
        var rowStyle=new Style(typeof(DataGridRow));rowStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty,new System.Windows.Data.Binding("Location")));files.RowStyle=rowStyle;
        var query=Ui.Input("",300);query.Tag="搜索 AniDB 作品…";var candidates=Ui.Table(("作品","Title",0),("状态","State",110));candidates.SelectionMode=DataGridSelectionMode.Single;
        var episodes=Ui.Table(("集数","Number",65),("剧集标题","Name",0),("类型","Type",85));
        var targetHost=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};var searchPanel=new DockPanel();var episodePanel=new DockPanel();var selectedTitle=Ui.Text("",18);var targetSummary=Ui.Text("",12,true);
        void ShowSearch(){candidates.SelectedItem=null;targetHost.Content=searchPanel;}

        async Task Search(CancellationToken ct){ShowSearch();if(query.Text.Trim().Length==0)throw new ArgumentException("请输入作品名称。");candidates.ItemsSource=(await shoko.AllAsync("Series/AniDB/Search?query="+Uri.EscapeDataString(query.Text.Trim()),ct)).Select(s=>new MatchCandidate(s.Int("ShokoID"),s.Int("ID"),s.Text("Title"),s.Int("ShokoID")>0?"已入库":"未入库")).ToArray();}
        async Task LoadEpisodes(CancellationToken ct)
        {
            if(candidates.SelectedItem is not MatchCandidate selected)throw new ArgumentException("请先选择目标作品。");var seriesId=selected.Id;
            if(seriesId<=0){if(!Ui.Confirm(this,"该作品尚未入库，将从 AniDB 拉取资料并创建系列，继续？"))return;await shoko.SendAsync($"Series/AniDB/{selected.AniDbId}/Refresh?immediate=true&createSeriesEntry=true",HttpMethod.Post,ct:ct);seriesId=(await shoko.SendAsync($"Series/AniDB/{selected.AniDbId}",ct:ct)).Int("ShokoID");}
            if(seriesId<=0)throw new InvalidOperationException("系列尚未创建，请检查 AniDB 账户或稍后刷新。");
            episodes.SelectedItems.Clear();episodes.ItemsSource=(await shoko.AllAsync($"Series/{seriesId}/Episode?includeDataFrom=AniDB&includeMissing=True&includeUnaired=True&includeHidden=True",ct)).Select(e=>new MatchEpisode(e.Int("IDs","ID"),e.Int("Number"),e.Text("Name"),e.Text("AniDB","Type"))).ToArray();selectedTitle.Text=selected.Title;targetSummary.Text=$"{episodes.Items.Count} 集 · 可多选后与左侧文件配对";targetHost.Content=episodePanel;
        }
        candidates.SelectionChanged+=(_,_)=>{if(candidates.SelectedItem is MatchCandidate)Run("读取目标分集",LoadEpisodes);};query.KeyDown+=(_,e)=>{if(e.Key==Key.Enter)Run("搜索 Anime",Search);};
        var plan=new List<MatchPlanRow>();var planGrid=Ui.Table(("文件","File",0),("待匹配剧集","Episodes",400));
        var planButton=Ui.Button("查看计划（0）",()=>{});planButton.IsEnabled=false;planButton.Width=150;
        void UpdatePlan(){planGrid.ItemsSource=plan.ToArray();planButton.Content=$"查看计划（{plan.Count}）";planButton.IsEnabled=plan.Count>0;}
        planButton.Click+=(_,_)=>{var body=new DockPanel();var dialog=Ui.Dialog(this,"待匹配计划 · 文件不会移动或改名",body,1050,640);var actions=Ui.Wrap(Ui.Button("移除选中计划",()=>{foreach(var row in planGrid.SelectedItems.Cast<MatchPlanRow>().ToArray())plan.Remove(row);UpdatePlan();}),Ui.Button("继续选择文件与剧集",dialog.Close));DockPanel.SetDock(actions,Dock.Bottom);body.Children.Add(actions);body.Children.Add(planGrid);try{dialog.ShowDialog();}finally{body.Children.Remove(planGrid);}};
        void Stage(bool sequential)
        {
            if(targetHost.Content!=episodePanel){status.Text="请先选择作品并进入剧集列表。";return;}
            var f=files.Items.Cast<MatchFile>().Where(x=>files.SelectedItems.Contains(x)).ToArray();var e=episodes.Items.Cast<MatchEpisode>().Where(x=>episodes.SelectedItems.Contains(x)).ToArray();
            if(f.Length==0||e.Length==0){status.Text="请同时选择文件与目标剧集。";return;}if(sequential&&f.Length!=e.Length){status.Text="逐一配对要求选中文件数与集数相同；按当前表格顺序配对。";return;}
            for(var i=0;i<f.Length;i++){var target=sequential?new[]{e[i]}:e;plan.RemoveAll(x=>x.FileId==f[i].Id);plan.Add(new(f[i].Id,f[i].Name,string.Join(" / ",target.Select(x=>$"{x.Number} · {x.Name} (#{x.Id})")),new FileEpisodeMatch(f[i].Id,target.Select(x=>x.Id).ToArray())));}UpdatePlan();status.Text=$"已加入计划：{plan.Count} 个文件；可继续选择或查看计划。";
        }
        clearUnrecognized=Ui.Button("清除未识别记录",()=>{
            if(fileMode.SelectedIndex!=0)return;
            var targets=files.Items.Cast<MatchFile>().Select(x=>x.Id).Distinct().ToArray();if(targets.Length==0)return;
            if(!Ui.Confirm(this,$"移除当前列表显示的 {targets.Length} 条未识别记录？\n范围受文件名过滤影响，与选中行无关。\n只删除 Shoko 中的记录，磁盘影片、NFO、图片及目录全部保留。\n对应待匹配计划将移除；之后扫描目录可重新发现这些文件。","清除未识别记录"))return;
            Run("清除未识别记录",async ct=>{
                var removed=new HashSet<int>();
                try{
                    var skipped=await new UnrecognizedFileCleaner(shoko).RemoveAsync(targets,id=>{removed.Add(id);plan.RemoveAll(p=>p.FileId==id);allFiles=allFiles.Where(f=>f.Id!=id).ToArray();matchingRawCount=Math.Max(allFiles.Length,matchingRawCount-1);UpdatePlan();FilterFiles();},Reporter(),ct);
                    status.Text=$"已移除 {removed.Count} 条未识别记录，跳过 {skipped} 条状态已变化的记录；磁盘文件保留。";
                }finally{if(removed.Count>0)InvalidateShokoCatalog();UpdatePlan();FilterFiles();}
            });
        });clearUnrecognized.IsEnabled=false;clearUnrecognized.ToolTip="清除当前过滤列表中的未识别记录，保留磁盘文件；重新扫描可再次发现。";
        matchingRefresh=Ui.Button("刷新文件",()=>Run("读取文件",Refresh));var filePanel=new DockPanel();var fileHeader=Ui.Col(Ui.Text("1  选择本地文件",20),Ui.Wrap(fileMode,matchingRefresh,fileSearch,clearUnrecognized),summary);DockPanel.SetDock(fileHeader,Dock.Top);filePanel.Children.Add(fileHeader);filePanel.Children.Add(files);
        var searchHeader=Ui.Col(Ui.Text("2  搜索并选择作品",20),Ui.Wrap(query,Ui.Button("搜索",()=>Run("搜索 Anime",Search)),Ui.Button("从媒体库选择",()=>Run("读取已有系列",async ct=>{ShowSearch();candidates.ItemsSource=(await shoko.AllAsync("Series",ct)).Select(s=>new MatchCandidate(s.Int("IDs","ID"),s.Int("IDs","AniDB"),s.Text("Name"),"已入库")).ToArray();}))),Ui.Text("点击作品进入剧集列表",12,true));DockPanel.SetDock(searchHeader,Dock.Top);searchPanel.Children.Add(searchHeader);searchPanel.Children.Add(candidates);
        var episodeHeader=Ui.Col(Ui.Wrap(Ui.Button("← 返回搜索结果",ShowSearch),Ui.Button("重新加载剧集",()=>Run("读取目标分集",LoadEpisodes))),selectedTitle,targetSummary);DockPanel.SetDock(episodeHeader,Dock.Top);episodePanel.Children.Add(episodeHeader);episodePanel.Children.Add(episodes);ShowSearch();
        var split=new Grid();split.ColumnDefinitions.Add(new ColumnDefinition());split.ColumnDefinitions.Add(new ColumnDefinition());var l=Ui.Card(filePanel);l.Margin=new Thickness(0,0,10,0);split.Children.Add(l);var r=Ui.Card(targetHost);r.Margin=new Thickness(10,0,0,0);Grid.SetColumn(r,1);split.Children.Add(r);
        var bottom=Ui.Col(Ui.Wrap(Ui.Button("逐一配对 → 计划",()=>Stage(true)),Ui.Button("选中文件 → 所选剧集",()=>Stage(false)),planButton,Ui.Button("确认匹配",()=>{if(plan.Count==0)return;if(!Ui.Confirm(this,$"提交 {plan.Count} 个文件的匹配计划？使用所列 Shoko 分集 ID，影片不移动、不改名。"))return;Run("提交逐集匹配",async ct=>{await VerifySafeImportAsync(ct);await new ShokoFileMatcher(shoko).ApplyAsync(plan.Select(x=>x.Match),Reporter(),ct);plan.Clear();UpdatePlan();InvalidateShokoCatalog();await Refresh(ct);status.Text="逐集匹配完成并已核实。";});})));
        var page=new DockPanel();DockPanel.SetDock(bottom,Dock.Bottom);page.Children.Add(bottom);page.Children.Add(split);return page;
    }
}

