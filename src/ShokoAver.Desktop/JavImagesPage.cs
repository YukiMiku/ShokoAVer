using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ShokoAver.Core;
using ShokoAver.Jav;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private Task javGalleryTask=Task.CompletedTask;
    private UIElement BuildJavImages(LibraryItem item,CancellationToken ct)
    {
        var movie=item.Movie!;var art=javLibrary.ArtworkFor(movie);var page=new DockPanel();var wall=new WrapPanel();var count=Ui.Text("正在读取图片…",12,true);var filter=Ui.Choice("全部图片","封面","剧照");var limit=12;
        var reset=Ui.Button("恢复默认封面",()=>{});var more=Ui.Button("加载更多剧照",()=>{});
        var header=Ui.Col(Ui.Wrap(LocalBackgroundButton(item),Ui.Button("导入本地封面",()=>{var file=Ui.PickFile(this,"图片|*.jpg;*.jpeg;*.png;*.webp;*.bmp");if(file is not null)Run("保存自定义封面",async token=>{if(new FileInfo(file).Length>20*1024*1024)throw new ArgumentException("图片不能超过 20 MB。");await CropAndSet(await File.ReadAllBytesAsync(file,token),token);});}),reset,Ui.Button("同步当前封面 / NFO",()=>Run("同步封面与 NFO",async token=>{if(movie.Poster is null)throw new InvalidOperationException("尚无可同步的封面。");await SetCover(await File.ReadAllBytesAsync(movie.Poster,token),token);})),Ui.Button("刷新来源剧照",()=>Run("获取 JAV 剧照",token=>javGalleryTask=Populate(true,token))),filter),count);
        DockPanel.SetDock(header,Dock.Top);page.Children.Add(header);DockPanel.SetDock(more,Dock.Bottom);page.Children.Add(more);page.Children.Add(Ui.Scroll(wall));
        async Task CropAndSet(byte[] bytes,CancellationToken token){var cropped=PosterCropEditor.Choose(this,bytes);if(cropped is null){status.Text="已取消裁剪，封面未修改。";return;}await SetCover(cropped,token);}
        async Task SetCover(byte[]? bytes,CancellationToken token)
        {
            javLibrary.Backup(Path.Combine(data.Root,"backups","jav-cover-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db"));
            movie=javLibrary.SetPosterAndSync(movie.Path,bytes);item.Movie=movie;item.Image=Ui.Bitmap(movie.Poster);
            foreach(var row in jav.All.Where(x=>x.Movie?.Path.Equals(movie.Path,StringComparison.OrdinalIgnoreCase)==true)){row.Movie=movie;row.Image=item.Image;}
            jav.Loaded=false;await Render(token);status.Text=bytes is null?"已恢复默认封面。":"封面与 NFO 已同步；Kodi 已入库作品请刷新信息。";
        }
        async Task Render(CancellationToken token)
        {
            wall.Children.Clear();reset.IsEnabled=movie.HasCustomPoster;var cards=new List<(string Label,string Location,bool Sample)>();
            if(movie.Poster is not null)cards.Add((movie.HasCustomPoster?"当前自定义封面":"当前封面",movie.Poster,false));
            var original=javLibrary.DefaultPoster(movie.Path);if(movie.HasCustomPoster&&original is not null&&File.Exists(original))cards.Add(("默认封面",original,false));
            if(art?.Cover?.Scheme=="https")cards.Add(("来源封面",art.Cover.AbsoluteUri,false));
            var samples=(art?.Samples??[]).Concat(movie.Metadata?.Samples??[]).Where(s=>Uri.TryCreate(s,UriKind.Absolute,out var uri)&&uri.Scheme=="https").Concat(JavLibrary.LocalSamples(movie)).Distinct().ToArray();
            count.Text=$"剧照 {samples.Length} 张 · 点击图片放大；可将任意图片设为封面。";more.Visibility=samples.Length>limit?Visibility.Visible:Visibility.Collapsed;
            cards.AddRange(samples.Take(limit).Select((s,i)=>($"剧照 {i+1}",s,true)));
            var jobs=new List<Func<Task>>();
            foreach(var card in cards.Where(c=>filter.SelectedIndex==0||(filter.SelectedIndex==1?!c.Sample:c.Sample)))
            {
                var picture=new Image{Height=card.Sample?145:240,Width=220,Stretch=Stretch.Uniform,Tag=card.Sample?"jav-sample-image":"jav-poster-image"};var message=Ui.Text("正在加载…",11,true);string? cached=null;
                var choose=Ui.Button("设为封面",()=>Run("保存自定义封面",async token=>{if(cached is null)throw new InvalidOperationException("请等待图片加载完成。");await CropAndSet(await File.ReadAllBytesAsync(cached,token),token);}));choose.IsEnabled=false;
                picture.MouseLeftButtonUp+=(_,_)=>{if(cached is not null)Ui.Dialog(this,card.Label,new Image{Source=Ui.Bitmap(cached),Stretch=Stretch.Uniform},1050,760).Show();};
                var background=Ui.Button("用作详情背景",()=>Run("保存作品背景",_=>{if(cached is null)throw new InvalidOperationException("请等待图片加载完成。");SaveDetailBackground(item,cached);return Task.CompletedTask;}));var box=Ui.Card(Ui.Col(Ui.Text(card.Label,14),picture,message,choose,background));box.Width=252;box.Padding=new Thickness(14);box.Margin=new Thickness(0,0,16,16);wall.Children.Add(box);
                jobs.Add(async()=>{try{cached=await CacheJavImageAsync(card.Location,art,token);picture.Source=Ui.Bitmap(cached);choose.IsEnabled=picture.Source is not null;message.Text=choose.IsEnabled?"点击图片放大":"图片无法解码";}catch(OperationCanceledException){}catch(Exception e)when(e is IOException or HttpRequestException or InvalidOperationException or JavSourceException){message.Text="加载失败，可刷新重试。";}});
            }
            if(cards.Count==0)wall.Children.Add(Ui.Text("暂无图片，可导入本地封面或从来源获取剧照。",16,true));
            using var gate=new SemaphoreSlim(3);await Task.WhenAll(jobs.Select(async job=>{await gate.WaitAsync(token);try{await job();}finally{gate.Release();}}));
        }
        async Task Populate(bool force,CancellationToken token)
        {
            try
            {
                await Render(token);
                if((force||((art?.Samples.Length??0)==0&&JavLibrary.LocalSamples(movie).Length==0))&&movie.Number.Length>0)
                {
                    count.Text="正在从来源获取剧照…";JavMovie? found=null;
                    foreach(var source in data.Settings.Sources){try{var candidate=(await engine.SearchAsync(movie.Number,[source],Reporter(),token)).FirstOrDefault();if(candidate is not null){found??=candidate;if(candidate.Samples.Length>0){found=candidate;break;}}}catch(Exception e)when(e is JavSourceException or HttpRequestException){} }
                    if(found is not null){javLibrary.RememberArtwork(movie.Path,found);art=found;await Render(token);}else count.Text="来源暂未提供图片，仍可导入本地封面。";
                }
            }
            catch(OperationCanceledException){}
            catch(Exception e)when(e is HttpRequestException or IOException or JavSourceException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException){count.Text="来源图片暂不可用；可点击刷新重试或导入本地封面。";}
        }
        reset.Click+=(_,_)=>Run("恢复默认封面",token=>SetCover(null,token));more.Click+=(_,_)=>{limit+=12;javGalleryTask=Populate(false,ct);};filter.SelectionChanged+=(_,_)=>javGalleryTask=Populate(false,ct);
        javGalleryTask=Populate(false,ct);return page;
    }
    private async Task<string> CacheJavImageAsync(string location,JavMovie? source,CancellationToken ct)
    {
        if(Path.IsPathFullyQualified(location)&&!location.StartsWith("https:",StringComparison.OrdinalIgnoreCase)&&File.Exists(location))return location;
        if(!Uri.TryCreate(location,UriKind.Absolute,out var url)||url.Scheme!="https")throw new InvalidOperationException("图片地址不可用。");
        var key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes((source?.Source??"nfo")+"|"+url.AbsoluteUri)));var cache=Path.Combine(data.Root,"cache","jav",key+".jpg");
        if(Ui.Bitmap(cache) is null){var bytes=await writer.DownloadJpegAsync(url,ct,source is null?null:JavWriter.CoverReferer(source));ct.ThrowIfCancellationRequested();Files.AtomicBytes(cache,bytes,true);}return cache;
    }
}



