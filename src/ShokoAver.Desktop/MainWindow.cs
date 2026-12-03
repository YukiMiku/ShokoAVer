using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ShokoAver.Core;
using ShokoAver.Jav;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow : Window
{
    private readonly LocalData data;
    private readonly JavLibrary javLibrary;
    private ShokoClient shoko;
    private JavEngine engine;
    private JavWriter writer;
    private readonly Sidecar sidecar = new();
    private CancellationTokenSource? operation;
    private readonly CancellationTokenSource lifetime = new();
    private readonly TextBlock status = Ui.Text("正在准备本地资料库…", 12, true);
    private readonly ProgressBar progress = new() { Height = 3, Visibility = Visibility.Collapsed, IsIndeterminate = true };
    private readonly ContentControl content = new();
    private readonly TextBox logs = new() { IsReadOnly = true, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 180, Visibility = Visibility.Collapsed };
    private readonly Dictionary<string, UIElement> pages = new();
    private readonly Dictionary<string, Button> navigation = new();
    private bool closing, ready;
    public MainWindow(LocalData data, bool autoStart = true)
    {
        Style = (Style)Application.Current.FindResource(typeof(Window));
        this.data = data; data.Settings.UseEmbedded=true; javLibrary = new JavLibrary(Path.Combine(data.Root, "jav", "openaver.db"));
        shoko = NewClient(); engine = new JavEngine(Proxy()); writer = new JavWriter(Proxy());
        Title = "ShokoAver · 本地媒体工作室";
        WindowStyle = WindowStyle.SingleBorderWindow; ResizeMode = ResizeMode.CanResize; WindowState = WindowState.Normal; ShowInTaskbar = true;
        var area = SystemParameters.WorkArea;
        Width = Math.Min(1440, Math.Max(640, area.Width - 64)); Height = Math.Min(940, Math.Max(480, area.Height - 64));
        MinWidth = Math.Min(960, Width); MinHeight = Math.Min(620, Height); WindowStartupLocation = WindowStartupLocation.Manual;
        Left = area.Left + (area.Width - Width) / 2; Top = area.Top + (area.Height - Height) / 2;
        ApplyTheme();
        var layout = new Grid();layout.SetResourceReference(Panel.BackgroundProperty,"WindowArtwork");layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(64)});layout.RowDefinitions.Add(new RowDefinition());
        var ambience=new Border{IsHitTestVisible=false};ambience.SetResourceReference(Border.BackgroundProperty,"WindowShade");Grid.SetRowSpan(ambience,2);layout.Children.Add(ambience);
        var bar=new DockPanel{Margin=new Thickness(24,7,24,7)};
        var logo=new Image{Source=Ui.Bitmap(Path.Combine(AppContext.BaseDirectory,"assets","shokoaver-mark.png")),Width=32,Height=32,Margin=new Thickness(0,0,12,0)};
        var brand=Ui.Row(logo,Ui.Col(Ui.Text("SHOKOAVER",18),Ui.Text("M I D N I G H T   C I N E M A",8,true)));brand.VerticalAlignment=VerticalAlignment.Center;brand.Margin=new Thickness(0,0,36,0);DockPanel.SetDock(brand,Dock.Left);bar.Children.Add(brand);
        var theme=Ui.Button("◐  外观",()=>{data.Settings.DarkTheme=!data.Settings.DarkTheme;ApplyTheme();data.Save();});theme.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(theme,Dock.Right);bar.Children.Add(theme);
        var links=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        foreach(var item in new[]{("library","\uE8B9","媒体库"),("import","\uE8B7","资源库"),("scrape","\uE721","在线刮削"),("kodi","\uE8A5","Kodi 工具"),("settings","\uE713","设置")})
        {
            var key=item.Item1;var button=Ui.Button(item.Item3,()=>Navigate(key));var icon=Ui.ThemeIcon(key,17);icon.Margin=new Thickness(0,0,9,0);button.Content=Ui.Row(icon,new TextBlock{Text=item.Item3,VerticalAlignment=VerticalAlignment.Center});button.Padding=new Thickness(15,12,15,12);button.Margin=new Thickness(0,0,8,0);button.BorderThickness=new Thickness(0,0,0,2);
            if(key=="library"){button.ToolTip="单击：恢复上次浏览界面；双击：返回收藏列表";button.MouseDoubleClick+=(_,e)=>{if(e.ChangedButton==MouseButton.Left){ReturnToLibraryCollection();e.Handled=true;}};}
            navigation[key]=button;links.Children.Add(button);
        }
        bar.Children.Add(new Viewbox{Child=links,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left});var chrome=new Border{Child=bar,BorderThickness=new Thickness(0,0,0,1)};chrome.SetResourceReference(Border.BackgroundProperty,"Sidebar");chrome.SetResourceReference(Border.BorderBrushProperty,"Line");layout.Children.Add(chrome);
        var main=new DockPanel{Margin=new Thickness(24,12,24,10)};Grid.SetRow(main,1);
        status.TextWrapping=TextWrapping.NoWrap;status.TextTrimming=TextTrimming.CharacterEllipsis;status.VerticalAlignment=VerticalAlignment.Center;
        var bottom = new DockPanel { Margin = new Thickness(0, 12, 0, 0) }; var cancel = Ui.Button("取消任务", () => operation?.Cancel()); var log = Ui.Button("日志", () => logs.Visibility = logs.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible);
        foreach(var action in new[]{cancel,log}){action.Padding=new Thickness(12,5,12,5);action.Margin=new Thickness(8,0,0,0);action.FontSize=12;}
        DockPanel.SetDock(cancel, Dock.Right); DockPanel.SetDock(log, Dock.Right); bottom.Children.Add(cancel); bottom.Children.Add(log); var connectivity=Ui.Button("AniDB 状态",()=>{var dialog=Ui.Dialog(this,"AniDB 连接状态",Ui.Scroll(BuildAniDbStatus()),680,580);var monitor=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(30)};monitor.Tick+=(_,_)=>_ = RefreshAniDbStatusAsync();dialog.Closed+=(_,_)=>monitor.Stop();monitor.Start();dialog.Show();_ = RefreshAniDbStatusAsync();});connectivity.FontSize=12;connectivity.Padding=new Thickness(10,5,10,5);DockPanel.SetDock(connectivity,Dock.Right);bottom.Children.Add(connectivity);bottom.Children.Add(status); DockPanel.SetDock(bottom, Dock.Bottom); main.Children.Add(bottom); DockPanel.SetDock(logs, Dock.Bottom); main.Children.Add(logs); DockPanel.SetDock(progress, Dock.Bottom); main.Children.Add(progress); main.Children.Add(content); layout.Children.Add(main); Content = layout;
        data.Logged += line => Dispatcher.InvokeAsync(() => { logs.AppendText(line + Environment.NewLine); logs.ScrollToEnd(); });
        if (autoStart) Loaded += (_, _) => Run("启动本地服务", InitializeAsync); Closing += OnClosing;
        Navigate("library");
    }
    private Uri? Proxy() { var value = LocalData.Unprotect(data.Settings.ProxyProtected); if (value.Length == 0) return null; if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https" or "socks5")) throw new ArgumentException("代理地址格式不正确。"); return uri; }
    private void InvalidateShokoCatalog() { catalog=null;animation.Loaded=false;jav.Loaded=false; }
    private ShokoClient NewClient() { InvalidateShokoCatalog(); return new(data.Settings.ShokoAddress, LocalData.Unprotect(data.Settings.Credentials), Path.Combine(data.Root, "cache", "shoko")); }
    private async Task InitializeAsync(CancellationToken ct)
    {
        if (data.Settings.UseEmbedded)
        {
            await Bootstrap.PrepareAsync(data, ct); shoko.Dispose(); shoko = NewClient(); await sidecar.StartAsync(Path.Combine(Bootstrap.HostDirectory, "ShokoAver.Host.exe"), data.Settings.DataRoot, ct);
            for (var i = 0; i < 90; i++) { ct.ThrowIfCancellationRequested(); try { await shoko.SendAsync("ImportFolder", ct: ct); break; } catch (HttpRequestException) { await Task.Delay(1000, ct); } catch (ShokoApiException e) when (e.Status is 401 or 503 or 500) { await Task.Delay(1000, ct); } if (i == 89) throw new TimeoutException("本地服务启动超时。"); }
        }
        ready = true; if(pages.ContainsKey("import"))await LoadFoldersAsync(ct); await LoadLibraryAsync(data.Settings.JavPartition, ct); status.Text = "本地资料库已就绪 · 导入目录以资源库设置为准 · 不自动移动或改名";
        if (File.Exists(Path.Combine(AppContext.BaseDirectory,"fresh-install.marker")) && !data.Settings.FirstRunGuideCompleted) Navigate("settings");
        if (pages.TryGetValue("import", out var importPage) && content.Content == importPage) await LoadFoldersAsync(ct);
    }
    private void Navigate(string key)
    {
        RememberLibraryScroll();
        if (!pages.TryGetValue(key, out var page)) { page = key switch { "library" => BuildLibrary(), "import" => BuildImport(), "scrape" => BuildScrape(), "kodi" => BuildKodi(), _ => BuildSettings() }; pages[key] = page; }
        backdropItem=key=="library"?libraryDetailItem:null;content.Content=key=="library"?libraryDetailView??page:page;activeArtwork=key;ApplyThemeArtwork();
        if(key=="library"){ApplyDetailBackdrop();RestoreLibraryScroll();}
        if(key=="scrape")refreshJavQueue?.Invoke();
        if(key=="library"&&ready&&operation is null)Run("刷新收藏",ct=>LoadLibraryAsync(data.Settings.JavPartition,ct));
        foreach(var item in navigation){item.Value.SetResourceReference(Control.BackgroundProperty,item.Key==key?"Selection":"Sidebar");item.Value.SetResourceReference(Control.ForegroundProperty,item.Key==key?"Accent":"Muted");item.Value.SetResourceReference(Control.BorderBrushProperty,item.Key==key?"Accent":"Sidebar");item.Value.FontWeight=item.Key==key?FontWeights.SemiBold:FontWeights.Normal;}
        if (key == "import" && ready) Run("读取导入目录", LoadFoldersAsync);
    }
    private async void Run(string name, Func<CancellationToken, Task> action)
    {
        if (operation is not null) { status.Text = "已有任务运行，可等待完成或取消任务。"; return; }
        using var source = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); operation = source; progress.Visibility = Visibility.Visible; status.Text = name + "…"; data.Log(name + "：开始");
        try { await action(source.Token); data.Log(name + "：完成"); if (status.Text.EndsWith('…')) status.Text = name + "已完成。"; }
        catch (OperationCanceledException) { status.Text = "任务已取消；已完成的写入保留。"; data.Log(name + "：取消"); }
        catch (Exception ex) { var message = ex switch { ShokoApiException s => $"Shoko 请求失败（{s.Status}）：{s.Code}", JavSourceException => "来源连接或解析失败，请检查来源与代理设置。", HttpRequestException => "无法连接服务，请检查连接设置。", UnauthorizedAccessException => "目录不可写，请检查权限。", InvalidOperationException => ex.Message, ArgumentException => ex.Message, TimeoutException => "服务响应超时，可稍后重试。", _ => "操作未完成（" + ex.GetType().Name + "），请检查日志。" }; status.Text = message; data.Log(name + "：失败 " + (ex is ShokoApiException api ? $"HTTP {api.Status} · {api.Code}" : ex.GetType().Name)); if(ex is ShokoApiException) _ = RefreshAniDbStatusAsync(); }
        finally { operation = null; progress.Visibility = Visibility.Collapsed; }
    }
    private IProgress<string> Reporter() => new Progress<string>(text => status.Text = text);
    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (closing) return; e.Cancel = true; closing = true; lifetime.Cancel(); operation?.Cancel(); IsEnabled = false; status.Text = "正在保存并关闭本地服务…";
        await System.Windows.Threading.Dispatcher.Yield();
        // Save first; only then hide the window while the owned host finishes gracefully.
        try { data.Save(); Hide(); var shutdownWatch=Stopwatch.StartNew();await sidecar.DisposeAsync();data.Log($"本地服务关闭：{shutdownWatch.Elapsed.TotalSeconds:F1} 秒；{(sidecar.LastStopGraceful?"正常退出":"超时终止，需检查服务日志")}"); shoko.Dispose(); engine.Dispose(); writer.Dispose(); } finally { lifetime.Dispose(); Close(); }
    }
    private void ApplyTheme()
    {
        var r = Application.Current.Resources; if (SystemParameters.HighContrast) { r["WindowArtwork"]=SystemColors.WindowBrush;r["WindowShade"]=Brushes.Transparent;r["InputSurface"]=SystemColors.WindowBrush;r["ControlSurface"]=SystemColors.ControlBrush;r["ArtworkTitle"]=SystemColors.WindowTextBrush;r["ArtworkMuted"]=SystemColors.WindowTextBrush;r["ArtworkAccent"]=SystemColors.WindowTextBrush;r["Background"] = SystemColors.WindowBrush; r["Panel"] = SystemColors.WindowBrush; r["Text"] = SystemColors.WindowTextBrush; r["Muted"] = SystemColors.WindowTextBrush; r["Line"] = SystemColors.WindowTextBrush; r["Accent"] = SystemColors.HighlightBrush; r["Hero"]=SystemColors.WindowBrush;r["Selection"]=SystemColors.ControlBrush;r["Hover"]=SystemColors.ControlBrush;r["OnAccent"]=SystemColors.HighlightTextBrush;r["Sidebar"]=SystemColors.WindowBrush;r["DetailSurface"]=SystemColors.WindowBrush;r["DetailVeil"]=SystemColors.WindowBrush;ApplyDetailBackdrop();foreach(Window window in Application.Current.Windows)NativeTheme.Apply(window);return; }
        foreach (var pair in new[] { ("OnAccent",data.Settings.DarkTheme?"#071115":"#FFFFFF"),("Sidebar",data.Settings.DarkTheme?"#E80C0F1B":"#EBF8F6F1"),("DetailSurface",data.Settings.DarkTheme?"#E5121C27":"#EDFFFFFF"),("DetailVeil",data.Settings.DarkTheme?"#65080C12":"#50F0F4FA"),("Hero",data.Settings.DarkTheme?"#152530":"#D8E7EC"),("Selection",data.Settings.DarkTheme?"#303047":"#E9DFCE"),("Hover",data.Settings.DarkTheme?"#1D303B":"#E3EDF7"),("Background", data.Settings.DarkTheme ? "#101321" : "#EFEEE9"), ("Panel", data.Settings.DarkTheme ? "#991B2033" : "#99FFFEFA"), ("Text", data.Settings.DarkTheme ? "#F2F5FD" : "#1B2B46"), ("Muted", data.Settings.DarkTheme ? "#94A8B8" : "#596D8A"), ("Line", data.Settings.DarkTheme ? "#605C5970" : "#80C7BDAA"), ("Accent", data.Settings.DarkTheme ? "#EBC88B" : "#886124") }) r[pair.Item1] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(pair.Item2));ApplyThemeArtwork();ApplyDetailBackdrop();foreach(Window window in Application.Current.Windows)NativeTheme.Apply(window);
    }
    private static void OpenPath(string path) { if (File.Exists(path) || Directory.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); else throw new IOException("文件不在本机可访问路径中。"); }
    private static string Names(JsonElement rows) => string.Join(" / ", rows.Rows().Select(x => { foreach (var path in new[] { new[] { "Name" }, new[] { "Title" }, new[] { "Staff", "Name" }, new[] { "Character", "Name" }, new[] { "Tag", "Name" } }) { var n = x.Text(path); if (n.Length > 0) return n; } return ""; }).Where(x => x.Length > 0).Distinct());
}




