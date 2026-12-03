using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ShokoAver.Core;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private UIElement? activeDetailPage; private ContentControl? activeDetailBody; private readonly Dictionary<string,Button> activeDetailTabs=new();
    private async Task ShowLibraryDetailAsync(Partition partition, LibraryItem item, CancellationToken ct)
    {
        var body=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};var tabs=new WrapPanel();var page=new DockPanel();activeDetailPage=page;activeDetailBody=body;activeDetailTabs.Clear();
        var title=Ui.Text(item.Title,26);title.MaxHeight=64;title.TextTrimming=TextTrimming.CharacterEllipsis;title.ToolTip=item.Title;title.Margin=new Thickness(0,0,0,4);
        var actions=Ui.Wrap(Ui.Button("← 返回收藏",()=>{ReturnToLibraryCollection();partition.Items.SelectedItem=null;}),Ui.Button("◈  作品背景",()=>EditDetailBackground(item)));
        var header=new Grid();header.ColumnDefinitions.Add(new ColumnDefinition());header.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});actions.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(actions,1);header.Children.Add(actions);
        var meta=Ui.Text(item.Origin+"  ·  "+(item.Movie is null?$"{item.Type}  ·  {item.Date}  ·  {item.Rating}":item.Subtitle),12,true);meta.Margin=new Thickness(0);var identity=Ui.Col(title,meta);identity.Margin=new Thickness(0,0,16,0);header.Children.Add(identity);
        var heading=new Border{Child=header,Padding=new Thickness(8,6,8,6),Margin=new Thickness(0,0,0,8),Background=Brushes.Transparent};
        DockPanel.SetDock(heading,Dock.Top);page.Children.Add(heading);var tabBar=new Border{Child=tabs,Padding=new Thickness(6),CornerRadius=new CornerRadius(10),Margin=new Thickness(0,0,0,8)};tabBar.SetResourceReference(Border.BackgroundProperty,"DetailSurface");DockPanel.SetDock(tabBar,Dock.Top);page.Children.Add(tabBar);page.Children.Add(body);RememberLibraryScroll();libraryDetailView=WrapDetailPage(item,page);libraryDetailItem=item;libraryDetailScroll.Clear();content.Content=libraryDetailView;_ = ReadDefaultBackdropAsync(item,ct);
        var cached=new Dictionary<string,UIElement>();var tabButtons=new Dictionary<string,Button>();int version=0;
        async Task Select(string key)
        {
            var current=++version;foreach(var pair in tabButtons)pair.Value.SetResourceReference(Control.BackgroundProperty,pair.Key==key?"Selection":"Panel");
            // Always read the selected section again: scans and metadata edits can change it.
            body.Content=Ui.Text("正在读取资料…",14,true);
            try{var view=await BuildDetailSectionAsync(item,key,ct);ct.ThrowIfCancellationRequested();cached[key]=view;if(current==version)body.Content=view;}
            catch(OperationCanceledException){}
            catch(Exception e){if(current==version){body.Content=Ui.Col(Ui.Text("这部分资料暂不可用。",20),Ui.Button("重试",()=>_ = Select(key)));data.Log("读取详情页："+e.GetType().Name);}}
        }
        foreach(var label in item.Movie is null?new[]{"概览","剧集","制作人员","图片","标签","文件"}:new[]{"概览","演员","图片","标签","文件"}){var key=label;var b=Ui.Button(label,()=>_ = Select(key));b.MinWidth=68;tabButtons[key]=b;activeDetailTabs[key]=b;tabs.Children.Add(b);}
        if(item.Movie is null)tabs.Children.Add(Ui.Button("编辑系列 / 来源",()=>Run("读取元数据来源",t=>EditMetadataAsync("Series",item.Id,t))));
        else tabs.Children.Add(Ui.Button("编辑作品资料",()=>EditJavMetadata(item)));
        foreach(Button tab in tabs.Children){tab.Padding=new Thickness(12,6,12,6);tab.Margin=new Thickness(0,0,6,0);}
        await Select("概览");
    }
    private static Grid DetailColumns(UIElement left,UIElement right,double leftWidth=260)
    {
        var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(leftWidth)});grid.ColumnDefinitions.Add(new ColumnDefinition());grid.Children.Add(left);Grid.SetColumn(right,1);if(right is FrameworkElement element)element.Margin=new Thickness(22,0,0,0);grid.Children.Add(right);return grid;
    }
    private async Task<UIElement> BuildDetailSectionAsync(LibraryItem item,string section,CancellationToken ct)
    {
        if(section=="文件")return await BuildDetailFilesAsync(item,ct);
        if(section=="剧集")return await BuildEpisodeCardsAsync(item,ct);
        if(section=="图片")
        {
            return item.Movie is not null?BuildJavImages(item,ct):await BuildSeriesImagesAsync(item,ct);
        }
        if(section is "制作人员" or "演员")return await BuildPeopleAsync(item,ct);
        if(section is "制作人员" or "演员" or "标签")
        {
            var wall=new WrapPanel();
            if(item.Movie is {} movie){foreach(var name in section=="标签"?movie.Metadata?.Tags??[]:movie.Metadata?.Actors??movie.Actors.Split(" / ",StringSplitOptions.RemoveEmptyEntries))wall.Children.Add(Ui.Card(Ui.Text(name,16)));}
            else{var entries=await shoko.SendAsync($"Series/{item.Id}/{(section=="标签"?"Tags":"Cast")}",ct:ct);foreach(var entry in entries.Rows()){var name=Names(JsonSerializer.SerializeToElement(new[]{entry}));var block=Ui.Card(Ui.Col(Ui.Text(name,16),Ui.Text(entry.Text("Role")+" "+entry.Text("Staff","Name"),12,true)));block.Width=250;block.Margin=new Thickness(0,0,16,16);wall.Children.Add(block);}}
            return Ui.Scroll(wall);
        }
        var poster=new Image{Source=item.Image,Width=260,MaxHeight=340,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,0,0,14),Tag="overview-poster"};
        var sidebar=Ui.Col(poster);sidebar.Tag="overview-sidebar";var right=new StackPanel{Tag="overview-main"};
        Border Facts(string title,params (string Label,string Value)[] values){var rows=new StackPanel();foreach(var value in values){var row=new Grid{Margin=new Thickness(0,0,0,7)};row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(58)});row.ColumnDefinitions.Add(new ColumnDefinition());var label=Ui.Text(value.Label,12,true);label.Margin=new Thickness(0);var text=Ui.Text(string.IsNullOrWhiteSpace(value.Value)?"—":value.Value,12);text.Margin=new Thickness(0);Grid.SetColumn(text,1);row.Children.Add(label);row.Children.Add(text);rows.Children.Add(row);}return Ui.Card(Ui.Col(Ui.Text(title,17),rows));}
        Border Description(string title,string? text){var description=Ui.Scroll(Ui.Text(string.IsNullOrWhiteSpace(text)?"暂无简介":text,14));description.MaxHeight=190;return Ui.Card(Ui.Col(Ui.Text(title,21),description));}
        if(item.Movie is {} m)
        {
            sidebar.Children.Add(Facts("作品信息",("番号",m.Number),("片商",m.Maker),("发行",m.Date),("导演",m.Metadata?.Director??""),("系列",m.Metadata?.Series??""),("状态",m.State)));
            var path=Ui.Text(Path.GetFileName(m.Path),12,true);path.TextWrapping=TextWrapping.NoWrap;path.TextTrimming=TextTrimming.CharacterEllipsis;path.ToolTip=m.Path;
            sidebar.Children.Add(Ui.Card(Ui.Col(Ui.Text("本地文件",17),path,Ui.Wrap(Ui.Button("播放",()=>Run("播放影片",_=>{OpenPath(m.Path);return Task.CompletedTask;})),Ui.Button("打开目录",()=>Run("打开目录",_=>{OpenPath(Path.GetDirectoryName(m.Path)!);return Task.CompletedTask;}))))));
            right.Children.Add(Description("作品简介",m.Metadata?.Description));right.Children.Add(Ui.Card(Ui.Col(Ui.Text("演员",20),Ui.Text(string.IsNullOrWhiteSpace(m.Actors)?"暂无演员资料":m.Actors,14))));
            var tags=m.Metadata?.Tags??[];if(tags.Length>0)right.Children.Add(Ui.Card(Ui.Col(Ui.Text("标签",20),OverviewChips(tags))));
            return Ui.Scroll(DetailColumns(sidebar,right));
        }
        var series=await shoko.SendAsync($"Series/{item.Id}",ct:ct);var eps=await shoko.AllAsync($"Series/{item.Id}/Episode?includeMissing=True&includeUnaired=True&includeHidden=True",ct);
        var tagsResponse=await shoko.SendAsync($"Series/{item.Id}/Tags",ct:ct);
        var provider=series.Int("IdentityProviderID");var source=series.Int("IdentitySource")==1?"TMDB":"AniDB";
        var statistics=Facts("系列信息与统计",("主身份",$"{source} #{provider}"),("类型",item.Type),("评分",item.Rating),("播出",item.Date),("剧集",$"{eps.Length} 集"),("已看",$"{eps.Count(e=>e.Text("Watched").Length>0)} 集"),("有文件",$"{eps.Count(e=>e.Int("Size")>0)} 集"));statistics.Tag="overview-statistics";sidebar.Children.Add(statistics);
        var sources=Facts("元数据站点",("AniDB",series.Int("IDs","AniDB").ToString()),("TMDB",string.Join(", ",series.At("IDs","TMDB","Show").Rows().Select(x=>x.ToString()))));
        ((StackPanel)sources.Child).Children.Add(Ui.Button("选择来源 / 编辑文字",()=>Run("编辑系列",t=>EditMetadataAsync("Series",item.Id,t))));sources.Tag="overview-sources";sidebar.Children.Add(sources);
        right.Children.Add(Description("系列简介",series.Text("Description")));
        var next=eps.FirstOrDefault(e=>e.Text("Watched").Length==0&&e.Int("Size")>0);if(next.ValueKind==JsonValueKind.Undefined)next=eps.FirstOrDefault();
        if(next.ValueKind==JsonValueKind.Object){var thumbnail=EpisodeThumbnail();thumbnail.Source=Ui.Bitmap(await shoko.ImageAsync(next.At("Images","Thumbnails").Rows().FirstOrDefault(),ct));var nextCard=Ui.Card(Ui.Col(Ui.Text("接下来观看",21),EpisodeSummary(next,thumbnail)));nextCard.Tag="next-episode-card";right.Children.Add(nextCard);}
        right.Children.Add(Ui.Card(Ui.Col(Ui.Text("前 10 个标签",20),OverviewChips(tagsResponse.Rows().Take(10).Select(tag=>Names(JsonSerializer.SerializeToElement(new[]{tag})))))));
        return Ui.Scroll(DetailColumns(sidebar,right));
    }
    private static WrapPanel OverviewChips(IEnumerable<string> names)
    {
        var wall=new WrapPanel();foreach(var name in names){var label=Ui.Text(name,12);label.Margin=new Thickness(0);var chip=new Border{Child=label,Padding=new Thickness(10,6,10,6),CornerRadius=new CornerRadius(7),Margin=new Thickness(0,0,8,8)};chip.SetResourceReference(Border.BackgroundProperty,"Selection");wall.Children.Add(chip);}return wall;
    }
    private async Task<UIElement> BuildDetailFilesAsync(LibraryItem item,CancellationToken ct,int? episodeId=null)
    {
        var table=Ui.Table(("文件","Name",280),("位置","Path",0));
        table.ItemsSource=item.Movie is {} m?new[]{new FileRow(Path.GetFileName(m.Path),m.Path)}:(await shoko.AllAsync(episodeId.HasValue?$"Episode/{episodeId}/File?include=AbsolutePaths":$"Series/{item.Id}/File?include=AbsolutePaths",ct)).SelectMany(f=>f.At("Locations").Rows().Select(l=>new FileRow(Path.GetFileName(l.Text("RelativePath")),ResolvePlayback(l)))).ToArray();
        var page=new DockPanel();var actions=Ui.Wrap(Ui.Button("播放选中文件",()=>{if(table.SelectedItem is FileRow f)Run("播放影片",_=>{OpenPath(f.Path);return Task.CompletedTask;});}),Ui.Button("打开所在目录",()=>{if(table.SelectedItem is FileRow f)Run("打开目录",_=>{OpenPath(Path.GetDirectoryName(f.Path)!);return Task.CompletedTask;});}));DockPanel.SetDock(actions,Dock.Top);page.Children.Add(actions);page.Children.Add(table);return page;
    }
    private async Task<UIElement> BuildEpisodeCardsAsync(LibraryItem item,CancellationToken ct)
    {
        var episodes=await shoko.AllAsync($"Series/{item.Id}/Episode?includeDataFrom=AniDB&includeMissing=True&includeUnaired=True&includeHidden=True",ct);var rows=new StackPanel();var search=Ui.Input("",250);search.Tag="搜索剧集标题或集号…";var type=Ui.Choice("全部类型","Episode","Special","Credits","Trailer","Parody","Other");var availability=Ui.Choice("全部剧集","有文件","缺失文件");var watch=Ui.Choice("全部观看状态","未看","已看");
        var images=new List<(Image View,JsonElement Episode)>();
        void Render()
        {
            rows.Children.Clear();images.Clear();foreach(var e in episodes.Where(e=>(search.Text.Length==0||(e.Int("Number")+" "+e.Text("Name")).Contains(search.Text,StringComparison.OrdinalIgnoreCase))&&(type.SelectedIndex==0||e.Text("AniDB","Type")==type.SelectedItem.ToString())&&(availability.SelectedIndex==0||(e.Int("Size")>0)==(availability.SelectedIndex==1))&&(watch.SelectedIndex==0||(e.Text("Watched").Length==0)==(watch.SelectedIndex==1))))
            {
                var ep=new EpisodeRow(e.Int("IDs","ID"),e.Int("Number"),e.Text("Name"),e);var image=EpisodeThumbnail();images.Add((image,e));
                var actions=Ui.Wrap(Ui.Button("本集文件",()=>Run("读取分集文件",async t=>{var files=await BuildDetailFilesAsync(item,t,ep.Id);Ui.Dialog(this,"分集文件",files,1000,650).Show();})),Ui.Button("图片来源",()=>Run("分集图片",t=>EditEpisodeImageAsync(ep,image,t))),Ui.Button("文字来源",()=>Run("分集文字",t=>EditMetadataAsync("Episode",ep.Id,t))));
                var card=Ui.Card(EpisodeSummary(e,image,actions));card.Tag="episode-card";rows.Children.Add(card);
            }
        }
        async Task Art(){try{using var gate=new SemaphoreSlim(6);await Task.WhenAll(images.ToArray().Select(async pair=>{await gate.WaitAsync(ct);try{pair.View.Source=Ui.Bitmap(await shoko.ImageAsync(pair.Episode.At("Images","Thumbnails").Rows().FirstOrDefault(),ct));}finally{gate.Release();}}));}catch(OperationCanceledException){}catch(HttpRequestException){}}
        void Update(){Render();_ = Art();}search.TextChanged+=(_,_)=>Update();foreach(var combo in new[]{type,availability,watch})combo.SelectionChanged+=(_,_)=>Update();Render();await Art();
        var filters=Ui.Card(Ui.Col(Ui.Text("搜索与筛选",20),search,type,availability,watch));filters.VerticalAlignment=VerticalAlignment.Top;var list=new DockPanel();var count=Ui.Text($"共 {episodes.Length} 集 · 已关联文件 {episodes.Count(e=>e.Int("Size")>0)} 集",17);var heading=Ui.Wrap(count,Ui.Button("刷新剧集",()=>Run("刷新剧集",async token=>{var refreshed=await BuildEpisodeCardsAsync(item,token);if(activeDetailBody is not null)activeDetailBody.Content=refreshed;})));DockPanel.SetDock(heading,Dock.Top);list.Children.Add(heading);if(episodes.Length>0&&episodes.All(e=>e.Int("Size")==0)){var hint=Ui.Text("分集资料已入库，但尚未关联影片。可在「在线刮削 → Anime」中逐集匹配未识别文件。",13,true);DockPanel.SetDock(hint,Dock.Top);list.Children.Add(hint);}if(episodes.Length==0)rows.Children.Add(Ui.Text("暂未读到剧集。扫描可能仍在处理，可稍后点击刷新剧集。",14,true));list.Children.Add(Ui.Scroll(rows));return DetailColumns(filters,list,280);
    }
}




