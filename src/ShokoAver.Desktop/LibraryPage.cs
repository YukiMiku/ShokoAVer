using System.ComponentModel;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ShokoAver.Core;
using ShokoAver.Jav;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private sealed class LibraryItem : INotifyPropertyChanged
    {
        public string Title { get; init; } = ""; public string Subtitle { get; init; } = ""; public string Search { get; set; } = ""; public string Type { get; set; } = ""; public string Date { get; set; } = ""; public string Rating { get; set; } = "";
        public int Id { get; init; }
        public JsonElement Series { get; init; }
        public Audience Audience { get; init; }
        public LocalMovie? Movie { get; set; }
        public string Origin => Movie is null ? "ANIME  /  SHOKO" : "JAV  /  LOCAL";
        private ImageSource? image; public ImageSource? Image { get => image; set { image = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Image))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
    private sealed class Partition
    {
        public Grid View { get; } = new(); public ListBox Items { get; } = new() { SelectionMode = SelectionMode.Extended }; public List<LibraryItem> All { get; set; } = [];
        public TextBox Search { get; } = Ui.Input("", 300); public ComboBox Filter { get; set; } = null!; public ComboBox Sort { get; } = Ui.Choice("标题 A–Z", "标题 Z–A", "日期最新");
        public string SourceFilter { get; set; } = "全部";
        public StackPanel Details { get; } = new(); public TextBlock Count { get; } = Ui.Text("正在整理收藏…", 13, true); public bool Loaded { get; set; }
        public int Limit { get; set; } = 160; public double ScrollOffset { get; set; }
        public Button? More { get; set; } public Button? Remove { get; set; }
    }
    private readonly Partition animation = new(), jav = new();
    private CatalogSnapshot? catalog;
    private ContentControl partitionView = null!;
    private CancellationTokenSource? detailCancellation;
    private Dictionary<int, JsonElement> identities = new();
    private UIElement BuildLibrary()
    {
        var page = new DockPanel();var libraryScroll=Ui.Scroll(page);libraryScroll.Tag="library-page-scroll";libraryScroll.CanContentScroll=false;libraryScroll.PreviewMouseWheel+=(_,e)=>{libraryScroll.ScrollToVerticalOffset(libraryScroll.VerticalOffset-e.Delta);e.Handled=true;}; var head = new DockPanel { Margin = new Thickness(0,0,0,12) };
        var pill = new Button { Width = 170, Height = 42, Margin = new Thickness(0), Padding = new Thickness(10), ToolTip = "点击切换全年龄 / 成人向；成人向包含 Anime 和 JAV。支持 Space / Enter。" };
        var track = new Grid { Width = 142 }; var mark = Ui.Text("", 12); mark.VerticalAlignment = VerticalAlignment.Center; mark.Margin = new Thickness(0);
        var dot = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left };
        var translate = new TranslateTransform(); dot.RenderTransform = translate; track.Children.Add(mark); track.Children.Add(dot); pill.Content = track;
        void Switch(bool animate)
        {
            var adult = data.Settings.JavPartition; pill.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(adult ? "#A73D55" : "#237354")); mark.Foreground = Brushes.White;
            mark.Text = adult ? "成人向  /  18+" : "全年龄  /  ALL"; mark.HorizontalAlignment = adult ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            AutomationProperties.SetName(pill, adult ? "成人向；点击切换全年龄" : "全年龄；点击切换成人向");
            if(animate)translate.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(adult?120:0,TimeSpan.FromMilliseconds(160)));else{translate.BeginAnimation(TranslateTransform.XProperty,null);translate.X=adult?120:0;}
            partitionView.Content = adult ? jav.View : animation.View;if(animate)Dispatcher.BeginInvoke(new Action(()=>libraryScroll.ScrollToVerticalOffset((adult?jav:animation).ScrollOffset)));
        }
        pill.Click += async (_, _) => { (data.Settings.JavPartition?jav:animation).ScrollOffset=libraryScroll.VerticalOffset; data.Settings.JavPartition = !data.Settings.JavPartition; data.Save(); Switch(true); try { await LoadLibraryAsync(data.Settings.JavPartition, lifetime.Token); } catch (OperationCanceledException) { } catch (Exception e) { data.Log("读取分区：" + e.GetType().Name); status.Text = "部分来源暂不可用，可以继续切换分区。"; } };
        pill.KeyDown += (_, e) => { if (e.Key == Key.Enter) { pill.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); e.Handled = true; } };
        DockPanel.SetDock(pill, Dock.Right); head.Children.Add(pill); head.Children.Add(Ui.Row(Ui.Text("媒体库", 24),new TextBlock{Text="  /  COLLECTION",FontSize=11,Margin=new Thickness(12,10,0,0),Foreground=(Brush)Application.Current.FindResource("Muted")})); DockPanel.SetDock(head, Dock.Top); page.Children.Add(head);
        BuildPartition(animation, false); BuildPartition(jav, true); partitionView = new ContentControl(); page.Children.Add(partitionView); Switch(false); return libraryScroll;
    }
    private void BuildPartition(Partition p, bool adult)
    {
        p.View.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); p.View.RowDefinitions.Add(new RowDefinition());
        p.View.ColumnDefinitions.Add(new ColumnDefinition()); p.View.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
        p.Filter = Ui.Choice("全部类型", "TV", "Movie", "OVA", "ONA", "Special", "仅有文件", "缺 NFO", "缺封面", "缺资料", "有番号", "无番号", "文件离线");
        p.Search.ToolTip = "搜索标题、番号、演员或片商";p.Search.Tag="搜索标题、演员、番号…"; AutomationProperties.SetName(p.Search,"搜索收藏");
        var hero=CollectionHero(adult,p.Count);
        var toolbar = Ui.Wrap(p.Search, p.Filter, p.Sort, Ui.Button("↻  刷新", () => Run("刷新媒体库", ct => LoadLibraryAsync(adult, ct, true))));
        p.Remove=Ui.Button("删除条目（保留文件）",()=>ConfirmLibraryRemoval(p));p.Remove.IsEnabled=false;
        var selectionTools=Ui.Wrap(Ui.Button("全选当前显示",()=>p.Items.SelectAll()),Ui.Button("取消选择",()=>p.Items.UnselectAll()),p.Remove);
        var management=Ui.Wrap(new Expander{Header="选择与管理",Content=selectionTools,Margin=new Thickness(0,0,22,10)});var tools = Ui.Col(hero,toolbar,management);
        if (adult)
        {
            var subtypes = new WrapPanel { Margin = new Thickness(0,0,0,6) }; var buttons = new Dictionary<string,Button>();
            void SelectType(string value) { p.SourceFilter = value; foreach (var b in buttons) { b.Value.SetResourceReference(Control.BackgroundProperty,b.Key==value?"Selection":"Panel"); b.Value.SetResourceReference(Control.BorderBrushProperty,b.Key==value?"Accent":"Line"); } FilterLibrary(p); }
            foreach(var type in new[]{"全部","Anime","JAV"}) { var value=type; var button=Ui.Button(type,()=>SelectType(value)); button.MinWidth=64; buttons[type]=button; subtypes.Children.Add(button); }
            toolbar.Children.Add(subtypes); SelectType("全部");
            var operations = Ui.Wrap(Ui.Button("媒体文件夹", EditJavFolders), Ui.Button("扫描 JAV", () => Run("扫描 JAV 目录", async ct => { await javLibrary.ScanAsync(data.Settings.LibraryRoots, Reporter(), ct); await LoadLibraryAsync(true, ct, true); })), Ui.Button("刮削选中 JAV", () => ScrapeLocal(false)), Ui.Button("补全 JAV 资料", () => ScrapeLocal(true)), Ui.Button("演员与片商", ShowStatistics), Ui.Button("导出 JAV 画廊", ExportGallery));
            management.Children.Add(new Expander { Header = "JAV 本地管理", Content = operations, Margin = new Thickness(0,0,0,10), Padding = new Thickness(0) });
        }
        Grid.SetColumnSpan(tools, 2); p.View.Children.Add(tools);
        p.Search.TextChanged += (_, _) => FilterLibrary(p); p.Filter.SelectionChanged += (_, _) => FilterLibrary(p); p.Sort.SelectionChanged += (_, _) => FilterLibrary(p);
        p.Items.ItemTemplate = (DataTemplate)XamlReader.Parse("<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><Border Width='174' Margin='0,0,16,24' Background='Transparent'><StackPanel><Grid Height='238' ClipToBounds='True'><TextBlock Text='SHOKOAVER' Foreground='{DynamicResource Muted}' FontSize='12' VerticalAlignment='Center' HorizontalAlignment='Center'/><Rectangle RadiusX='10' RadiusY='10' Width='174' Height='238'><Rectangle.Fill><ImageBrush ImageSource='{Binding Image}' Stretch='UniformToFill' AlignmentX='Center' AlignmentY='Center'/></Rectangle.Fill></Rectangle><Border HorizontalAlignment='Left' VerticalAlignment='Top' Background='{DynamicResource Panel}' CornerRadius='6' Margin='8' Padding='5'><CheckBox IsChecked='{Binding IsSelected,RelativeSource={RelativeSource AncestorType=ListBoxItem},Mode=TwoWay}' Margin='0' ToolTip='选择此条目' AutomationProperties.Name='选择媒体库条目'/></Border></Grid><TextBlock Text='{Binding Origin}' Margin='2,12,2,6' FontSize='10' Foreground='{DynamicResource Accent}'/><TextBlock Text='{Binding Title}' Margin='2,0,2,4' FontSize='14' FontWeight='SemiBold' Height='42' TextWrapping='Wrap' TextTrimming='CharacterEllipsis' ToolTip='{Binding Title}'/><TextBlock Text='{Binding Subtitle}' Margin='2,0,2,8' FontSize='11' Foreground='{DynamicResource Muted}' TextTrimming='CharacterEllipsis'/></StackPanel></Border></DataTemplate>");
        ScrollViewer.SetVerticalScrollBarVisibility(p.Items,ScrollBarVisibility.Disabled);ScrollViewer.SetCanContentScroll(p.Items,false);
        p.Items.ItemsPanel = (ItemsPanelTemplate)XamlReader.Parse("<ItemsPanelTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><WrapPanel/></ItemsPanelTemplate>");
        void OpenSelected(){if(p.Items.SelectedItem is LibraryItem item){detailCancellation?.Cancel();detailCancellation?.Dispose();detailCancellation=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);_ = ShowLibraryDetailAsync(p,item,detailCancellation.Token);}}
        p.Items.AddHandler(UIElement.MouseLeftButtonUpEvent,new MouseButtonEventHandler((_,e)=>{if(Keyboard.Modifiers==ModifierKeys.None&&e.OriginalSource is DependencyObject source&&SelectionCheckbox(source) is null&&ItemsControl.ContainerFromElement(p.Items,source) is ListBoxItem)OpenSelected();}),true);
        p.Items.KeyDown+=(_,e)=>{if(e.Key==Key.Enter&&SelectionCheckbox(e.OriginalSource as DependencyObject) is null){OpenSelected();e.Handled=true;}};
        AttachLibraryRemoval(p);
        var body = new DockPanel(); var more = Ui.Button("加载更多收藏", () => { p.Limit += 160; FilterLibrary(p); Run("读取海报",ct=>LoadPostersAsync(p,ct)); });p.More=more; DockPanel.SetDock(more, Dock.Bottom); body.Children.Add(more); body.Children.Add(p.Items); Grid.SetRow(body, 1); p.View.Children.Add(body);

    }
    private readonly SemaphoreSlim catalogGate = new(1);
    private async Task LoadLibraryAsync(bool adult, CancellationToken ct, bool refresh = false)
    {
        var p = adult ? jav : animation; if (p.Loaded && !refresh) return;
        var local = adult ? javLibrary.All().Select(m => new LibraryItem { Title = m.Title, Subtitle = m.Number + " · " + m.State, Search = string.Join(" ",m.Title,m.Number,m.Actors,m.Maker), Date=m.Date, Movie=m, Audience=Audience.Adult, Image=Ui.Bitmap(m.Poster) }).ToList() : [];
        if(adult){p.All=local;p.Loaded=true;FilterLibrary(p);}
        await catalogGate.WaitAsync(ct);
        try
        {
            if(catalog is null || refresh)
            {
                catalog = await new ShokoCatalog(shoko).LoadAsync(ct);
                try { identities=(await shoko.AllAsync("ImportFolder",ct)).Where(f=>f.Int("IdentitySeriesID")>0).GroupBy(f=>f.Int("IdentitySeriesID")).ToDictionary(g=>g.Key,g=>g.First()); } catch(Exception e) when(e is ShokoApiException or HttpRequestException) { }
            }
        }
        catch(Exception e) when(e is ShokoApiException or HttpRequestException) { status.Text="Shoko 暂不可用；JAV 收藏仍可浏览。"; if(!adult)throw; }
        finally { catalogGate.Release(); }
        if(adult)local=javLibrary.All().Select(m=>new LibraryItem{Title=m.Title,Subtitle=m.Number+" · "+m.State,Search=string.Join(" ",m.Title,m.Number,m.Actors,m.Maker),Date=m.Date,Movie=m,Audience=Audience.Adult,Image=Ui.Bitmap(m.Poster)}).ToList();
        var selected = catalog?.Items.Where(x=>x.Audience==(adult?Audience.Adult:Audience.General)) ?? [];
        p.All = selected.Select(x =>
        {
            var s=x.Series;var a=x.Provider; var rating=a.At("Rating");
            return new LibraryItem{Title=s.Text("Name"),Subtitle=a.Text("Type")+" · "+s.Int("Size")+" 集",Search=s.Text("Name")+" "+s.Text("Description")+" "+a.Text("Title")+" "+string.Join(" ",a.At("Titles").Rows().Select(t=>t.Text("Name"))),Id=x.Id,Series=s,Audience=x.Audience,Type=a.Text("Type"),Date=a.Text("AirDate"),Rating=rating.At("Value").ValueKind==JsonValueKind.Number&&rating.Int("MaxValue")>0?(rating.At("Value").GetDouble()*10/rating.Int("MaxValue")).ToString("F1")+" / 10":""};
        }).Concat(local).ToList();
        p.Loaded=true;FilterLibrary(p);
        await LoadPostersAsync(p,ct);
        if(catalog?.Cached==true)status.Text="正在显示缓存收藏；成人向归类保留上次来源标记。";
    }
    private async Task LoadPostersAsync(Partition p,CancellationToken ct)
    {
        using var gate=new SemaphoreSlim(6);await Task.WhenAll(p.Items.ItemsSource.Cast<LibraryItem>().Where(x=>x.Movie is null&&x.Image is null).Select(async item=>{await gate.WaitAsync(ct);try{item.Image=Ui.Bitmap(Appearances.Read(DetailKey(item)+":poster").Image)??Ui.Bitmap(await shoko.ImageAsync(item.Series.At("Images","Posters").Rows().FirstOrDefault(),ct));}catch(HttpRequestException){}finally{gate.Release();}}));
    }
    private void FilterLibrary(Partition p)
    {
        IEnumerable<LibraryItem> rows=p.All;var q=p.Search.Text.Trim();if(q.Length>0)rows=rows.Where(x=>x.Search.Contains(q,StringComparison.OrdinalIgnoreCase));
        if(p.SourceFilter=="Anime")rows=rows.Where(x=>x.Movie is null);else if(p.SourceFilter=="JAV")rows=rows.Where(x=>x.Movie is not null);
        var f=p.Filter.SelectedItem?.ToString()??"";
        rows=rows.Where(x=>f switch{
            "全部类型"=>true,"缺 NFO"=>x.Movie is {HasNfo:false},"缺封面"=>x.Movie is {} m&&!m.HasCover,"缺资料"=>x.Movie is {} m&&(!m.HasNfo||!m.HasCover),"有番号"=>x.Movie?.Number.Length>0,"无番号"=>x.Movie is {} m&&m.Number.Length==0,"文件离线"=>x.Movie is {} m&&!File.Exists(m.Path),
            "仅有文件"=>x.Movie is {} m?File.Exists(m.Path):x.Series.Int("Sizes","Local","Episodes")>0||x.Series.Int("Sizes","Local","Files")>0,_=>x.Type.Equals(f,StringComparison.OrdinalIgnoreCase)});
        rows=p.Sort.SelectedIndex switch{1=>rows.OrderByDescending(x=>x.Title),2=>rows.OrderByDescending(x=>x.Date),_=>rows.OrderBy(x=>x.Title)};
        var list=rows.ToList();var selectedKeys=p.Items.SelectedItems.Cast<LibraryItem>().Select(LibraryKey).ToHashSet();p.Items.ItemsSource=list.Take(p.Limit).ToArray();foreach(var item in p.Items.Items.Cast<LibraryItem>().Where(x=>selectedKeys.Contains(LibraryKey(x))))p.Items.SelectedItems.Add(item);UpdateLibrarySelection(p);if(p.More is not null)p.More.Visibility=list.Count>p.Limit?Visibility.Visible:Visibility.Collapsed;p.Count.Text=$"{p.All.Count} 部收藏  ·  Anime {p.All.Count(x=>x.Movie is null)}  ·  JAV {p.All.Count(x=>x.Movie is not null)}  /  当前筛选 {list.Count}";
    }
    private sealed record EpisodeRow(int Id, int Number, string Name, JsonElement Data);
    private sealed record FileRow(string Name, string Path);
    private string ResolvePlayback(JsonElement location)
    {
        var absolute=location.Text("AbsolutePath");if(File.Exists(absolute)||!data.Settings.UseEmbedded)return absolute;
        if(!data.Settings.PlaybackRoots.TryGetValue(location.Int("ImportFolderID"),out var original))return absolute;
        var root=Path.GetFullPath(original).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        var candidate=Path.GetFullPath(Path.Combine(root,location.Text("RelativePath").TrimStart('/','\\')));
        return candidate.StartsWith(root,StringComparison.OrdinalIgnoreCase)?candidate:absolute;
    }
    private void EditJavFolders()
    {
        var box = Ui.Input(string.Join(Environment.NewLine, data.Settings.LibraryRoots), 560); box.AcceptsReturn = true; box.Height = 230; var window = Ui.Dialog(this, "JAV 媒体目录", new Grid(), 650, 430);
        window.Content = new Border { Padding = new Thickness(24), Child = Ui.Col(Ui.Text("每行一个目录，扫描只读取影片与已有资料。", 13, true), box, Ui.Wrap(Ui.Button("添加目录", () => { var dir = Ui.PickFolder(window); if (dir is not null) box.Text += (box.Text.Length > 0 ? Environment.NewLine : "") + dir; }), Ui.Button("保存", () => { data.Settings.LibraryRoots = box.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(); data.Save(); window.Close(); }))) }; window.ShowDialog();
    }
    private void ScrapeLocal(bool missing)
    {
        var items = (missing ? jav.All.Where(x => x.Movie is { } m && (!m.HasNfo || !m.HasCover)) : jav.Items.SelectedItems.Cast<LibraryItem>()).Select(x => x.Movie).OfType<LocalMovie>().Where(m => m.Number.Length > 0 && File.Exists(m.Path)).ToArray();
        if (items.Length == 0) { status.Text = "没有可刮削的本地影片；请先扫描并选择有番号的影片。"; return; }
        if (!Ui.Confirm(this, $"将为 {items.Length} 部影片写入同名 NFO、海报和背景图。\n已有资料：{(data.Settings.Overwrite ? "覆盖并先备份" : "保留")}。影片不会移动或改名。")) return;
        Run("刮削本地影片", async ct => { var failed = new List<string>(); foreach (var item in items) { ct.ThrowIfCancellationRequested(); try { var result = await engine.SearchAsync(item.Number, data.Settings.Sources, Reporter(), ct); var found = result.FirstOrDefault(); if (found is null) { failed.Add(item.Number); continue; } await writer.WriteAsync(found, item.Path, data.Settings.OutputDirectory, data.Settings.Overwrite, data.Settings.TitleFormat, data.Settings.DownloadArt, ct); javLibrary.Remember(found); javLibrary.Save(JavLibrary.Read(item.Path)); javLibrary.RememberArtwork(item.Path,found); } catch (Exception e) when (e is JavSourceException or HttpRequestException or IOException) { failed.Add(item.Number); } } await LoadLibraryAsync(true, ct, true); Files.AtomicText(Path.Combine(data.Root, "jav", "last-failed.txt"), string.Join(Environment.NewLine, failed), true); status.Text = $"批量完成：成功 {items.Length - failed.Count} / {items.Length}；失败清单已保存。"; });
    }
    private void ShowStatistics()
    {
        var rows = jav.All.Select(x => x.Movie).OfType<LocalMovie>().ToArray(); var content = Ui.Col(Ui.Text($"{rows.Length} 部影片 · {rows.Sum(x => x.Bytes) / 1024d / 1024 / 1024:F1} GB", 22), Ui.Text("点击演员或片商筛选媒体库", 13, true));
        var window = Ui.Dialog(this, "片库统计与女优墙", Ui.Scroll(content), 800, 700);
        foreach (var group in new[] { ("女优", rows.SelectMany(m => m.Actors.Split(" / ", StringSplitOptions.RemoveEmptyEntries))), ("片商", rows.Select(m => m.Maker).Where(x => x.Length > 0)) }) { content.Children.Add(Ui.Text(group.Item1, 20)); var wall = new WrapPanel(); foreach (var item in group.Item2.GroupBy(x => x).OrderByDescending(g => g.Count()).Take(100)) { var name = item.Key; wall.Children.Add(Ui.Button(name + " · " + item.Count(), () => { jav.Search.Text = name; window.Close(); })); } content.Children.Add(wall); }
        window.ShowDialog();
    }
    private void ExportGallery()
    {
        var file = Ui.SaveFile(this, "ShokoAver-片库.html", "HTML 网页|*.html"); if (file is null) return; var rows = (jav.Items.SelectedItems.Count > 0 ? jav.Items.SelectedItems.Cast<LibraryItem>() : jav.Items.ItemsSource.Cast<LibraryItem>()).Where(x => x.Movie is not null).ToArray();
        Run("导出离线画廊", async ct => { var html = new StringBuilder("<!doctype html><meta charset='utf-8'><meta name='viewport' content='width=device-width'><title>ShokoAver 片库</title><style>body{background:#111820;color:#edf3fa;font:16px sans-serif;margin:36px}main{display:grid;grid-template-columns:repeat(auto-fill,minmax(220px,1fr));gap:24px}article{padding:16px;background:#1b2633;border-radius:12px}img{width:100%;height:280px;object-fit:contain}small{color:#aac0d4}</style><h1>ShokoAver · 本地片库</h1><main>"); foreach (var item in rows) { ct.ThrowIfCancellationRequested(); var m = item.Movie!; html.Append("<article>"); if (m.HasCover) { var bytes = await File.ReadAllBytesAsync(m.Poster!, ct); html.Append("<img alt='' src='data:image/jpeg;base64," + Convert.ToBase64String(JavWriter.ToJpeg(bytes)) + "'>"); } html.Append("<h3>" + WebUtility.HtmlEncode(m.Title) + "</h3><small>" + WebUtility.HtmlEncode(m.Number + " · " + m.Actors) + "</small></article>"); } html.Append("</main>"); Files.AtomicText(file, html.ToString(), true); status.Text = $"已导出 {rows.Length} 部影片，可离线浏览。"; });
    }
}





