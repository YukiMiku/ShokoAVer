using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShokoAver.Core;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    internal async Task<int> VerifyRealLibraryAsync(string output)
    {
        var result=new Dictionary<string,object?>();using var ct=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try
        {
            await InitializeAsync(ct.Token);if(Environment.GetEnvironmentVariable("SHOKOAVER_VERIFY_ANIDB")=="16166"){using var identity=new ShokoIdentityClient(shoko.Address,shoko.Key);await identity.EnsureAniDbAnimeAsync(16166,ct.Token);var metadata=await shoko.SendAsync("Series/AniDB/16166",ct:ct.Token);var episodes=await shoko.AllAsync("Series/AniDB/16166/Episode",ct.Token);result["AniDb16166MetadataReady"]=metadata.ValueKind==JsonValueKind.Object;result["AniDb16166Episodes"]=episodes.Length;result["IdentityConfirmationSubmitted"]=false;}var connectivity=await shoko.SendAsync("Init/Connectivity",ct:ct.Token);result["Connectivity"]=new{HttpBanned=connectivity.At("IsAniDBHttpBanned"),UdpBanned=connectivity.At("IsAniDBUdpBanned"),UdpReachable=connectivity.At("IsAniDBUdpReachable")};var rows=new List<object>();
            IEnumerable<DependencyObject> Descendants(DependencyObject node){yield return node;for(var i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Descendants(VisualTreeHelper.GetChild(node,i)))yield return child;}
            void Layout(){var root=(FrameworkElement)Content;root.Measure(new Size(Width,Height-40));root.Arrange(new Rect(0,0,Width,Height-40));root.UpdateLayout();}
            // Measure with unlimited parent height, as in the real scrolling episode list.
            var stress=new List<object>();
            foreach(var width in new[]{520d,850d,1100d})
            {
                var sample=JsonSerializer.SerializeToElement(new{Number=1,Name="布局验证：长标题与长简介",Description=string.Join("\n\n",Enumerable.Repeat("这是用于验证滚动和卡片尺寸的普通测试文本。",200)),Duration="00:24:00",Size=1});
                var image=EpisodeThumbnail();var card=Ui.Card(EpisodeSummary(sample,image,Ui.Wrap(Ui.Button("本集文件",()=>{}),Ui.Button("图片来源",()=>{}),Ui.Button("文字来源",()=>{}))));
                card.Measure(new Size(width,double.PositiveInfinity));card.Arrange(new Rect(new Point(),card.DesiredSize));card.UpdateLayout();
                var scroll=Descendants(card).OfType<ScrollViewer>().Single(v=>Equals(v.Tag,"episode-description"));var imageY=image.TransformToAncestor(card).Transform(new Point()).Y;
                if(card.ActualHeight>290||scroll.ViewportHeight<=0||scroll.ScrollableHeight<=0||imageY>24)throw new InvalidOperationException("long_episode_layout_failed");
                stress.Add(new{Width=width,CardHeight=card.ActualHeight,ThumbnailY=imageY,DescriptionViewport=scroll.ViewportHeight,DescriptionScrollableHeight=scroll.ScrollableHeight});
            }
            result["LongDescriptionLayout"]=stress;
            await LoadLibraryAsync(false,ct.Token);await LoadLibraryAsync(true,ct.Token);
            foreach(var item in animation.All.Concat(jav.All).Where(x=>x.Movie is null))
            {
                await ShowLibraryDetailAsync(item.Audience==Audience.Adult?jav:animation,item,ct.Token);Layout();
                var nextCard=activeDetailBody?.Content is DependencyObject overview?Descendants(overview).OfType<Border>().FirstOrDefault(v=>Equals(v.Tag,"next-episode-card")):null;
                var nextImage=nextCard is null?null:Descendants(nextCard).OfType<Image>().FirstOrDefault(v=>Equals(v.Tag,"episode-thumbnail"));
                var thumbnailFrame=nextCard is null?null:Descendants(nextCard).OfType<Border>().FirstOrDefault(b=>b.ClipToBounds&&Math.Abs(b.Height-180)<1);
                if(nextCard is not null&&(nextCard.ActualHeight>350||nextImage is null||thumbnailFrame is null||Math.Abs(thumbnailFrame.ActualHeight-180)>2))throw new InvalidOperationException("next_episode_layout_failed");
                var overviewRoot=(DependencyObject)activeDetailBody!.Content;var elements=Descendants(overviewRoot).OfType<FrameworkElement>().ToArray();
                FrameworkElement Tagged(string tag)=>elements.Single(e=>Equals(e.Tag,tag));
                var sidebar=Tagged("overview-sidebar");var main=Tagged("overview-main");var stats=Tagged("overview-statistics");var sources=Tagged("overview-sources");var poster=Tagged("overview-poster");
                if(!Descendants(sidebar).Contains(stats)||!Descendants(sidebar).Contains(sources)||stats.TransformToAncestor(sidebar).Transform(new Point()).Y<poster.ActualHeight||sources.TransformToAncestor(sidebar).Transform(new Point()).Y<=stats.TransformToAncestor(sidebar).Transform(new Point()).Y)throw new InvalidOperationException("overview_sidebar_order_failed");
                var originalWidth=Width;Width=960;Layout();var compactMainWidth=main.ActualWidth;if(compactMainWidth<400)throw new InvalidOperationException("overview_compact_main_too_narrow");Width=originalWidth;Layout();
                // Only the explicitly identified all-ages reference series may be captured.
                var series=await shoko.SendAsync($"Series/{item.Id}",ct:ct.Token);
                if(series.Int("IDs","AniDB")==5252)
                {
                    Directory.CreateDirectory(output);var originalTheme=data.Settings.DarkTheme;var originalHeight=Height;Width=1440;Height=940;
                    void CaptureOverview(string name){var visual=(FrameworkElement)Content;var bitmap=new RenderTargetBitmap((int)Width,(int)(Height-40),96,96,PixelFormats.Pbgra32);bitmap.Render(visual);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(Path.Combine(output,name));encoder.Save(file);}
                    foreach(var dark in new[]{true,false}){data.Settings.DarkTheme=dark;ApplyTheme();Layout();CaptureOverview(dark?"anime-overview-dark.png":"anime-overview-light.png");}
                    var overviewScroll=(ScrollViewer)overviewRoot;overviewScroll.ScrollToEnd();Layout();CaptureOverview("anime-overview-sidebar-light.png");result["OverviewSidebarScrollReachable"]=sources.TransformToAncestor(overviewScroll).Transform(new Point()).Y+sources.ActualHeight<=overviewScroll.ViewportHeight+1;overviewScroll.ScrollToTop();
                    activeDetailBody!.Content=await BuildPeopleAsync(item,ct.Token);
                    foreach(var dark in new[]{true,false}){data.Settings.DarkTheme=dark;ApplyTheme();Layout();CaptureOverview(dark?"people-dark.png":"people-light.png");}
                    result["PeopleCards"]=Descendants((DependencyObject)activeDetailBody.Content).OfType<Button>().Count(b=>Equals(b.Content,"补全 / 编辑人物"));
                    result["PeoplePortraits"]=Descendants((DependencyObject)activeDetailBody.Content).OfType<Image>().Count(i=>i.Source is not null);
                    result["EmptyPeopleHasSourceAction"]=Descendants((DependencyObject)activeDetailBody.Content).OfType<Button>().Any(b=>Equals(b.Content,"检查演职员来源"));
                    data.Settings.DarkTheme=originalTheme;ApplyTheme();Width=originalWidth;Height=originalHeight;Layout();result["AllAgesOverviewPreview"]=true;
                }
                activeDetailTabs["剧集"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));for(var i=0;i<500&&activeDetailBody?.Content is not Grid;i++)await Task.Delay(50,ct.Token);
                var root=(FrameworkElement)Content;root.Measure(new Size(Width,Height-40));root.Arrange(new Rect(0,0,Width,Height-40));root.UpdateLayout();
                var episodeCards=activeDetailBody?.Content is DependencyObject body?Descendants(body).OfType<TextBlock>().Count(t=>t.Text.StartsWith("第 ")&&t.Text.Contains(" 集 · ")):0;
                var all=await shoko.AllAsync($"Series/{item.Id}/Episode?includeMissing=True&includeUnaired=True&includeHidden=True",ct.Token);
                var cards=activeDetailBody?.Content is DependencyObject section?Descendants(section).OfType<Border>().Where(v=>Equals(v.Tag,"episode-card")).ToArray():[];
                if(cards.Any(c=>c.ActualHeight>290||Descendants(c).OfType<Image>().Any(i=>i.TransformToAncestor(c).Transform(new Point()).Y>24)))throw new InvalidOperationException("real_episode_layout_failed");
                rows.Add(new{SeriesID=item.Id,ApiEpisodes=all.Length,VisibleEpisodeCards=episodeCards,MaxCardHeight=cards.Select(c=>c.ActualHeight).DefaultIfEmpty().Max(),NextCardHeight=nextCard?.ActualHeight,NextHasThumbnail=nextImage?.Source is not null,StatisticsAndSourcesInSidebar=true,CompactMainWidth=compactMainWidth});if(episodeCards!=all.Length)throw new InvalidOperationException("real_episode_cards_mismatch");
            }
            result["Series"]=rows;result["RealLibraryUiVerified"]=rows.Count>0;
            Navigate("scrape");matchingRefresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));while(operation is not null)await Task.Delay(50,ct.Token);
            var layout=(FrameworkElement)Content;layout.Measure(new Size(Width,Height-40));layout.Arrange(new Rect(0,0,Width,Height-40));layout.UpdateLayout();
            result["MatchingApiRows"]=matchingRawCount;result["MatchingVisibleFiles"]=matchingFiles.Items.Count;
            result["NoBlankMatchingRows"]=matchingFiles.Items.Cast<MatchFile>().All(f=>!string.IsNullOrWhiteSpace(f.Name));
            var firstRow=matchingFiles.ItemContainerGenerator.ContainerFromIndex(0) as DataGridRow;var top=firstRow?.TransformToAncestor(matchingFiles).Transform(new Point(0,0)).Y;
            result["FirstMatchingRowY"]=top;result["MatchingFilesStartBelowHeader"]=matchingFiles.Items.Count==0||(top.HasValue&&top>=0&&top<80);
            if(result["NoBlankMatchingRows"] is not true||result["MatchingFilesStartBelowHeader"] is not true)throw new InvalidOperationException("matching_layout_assertion_failed");
            Button FindButton(string label)=>Descendants((DependencyObject)content.Content).OfType<Button>().First(b=>Equals(b.Content,label));
            FindButton("从媒体库选择").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));while(operation is not null)await Task.Delay(50,ct.Token);Layout();
            var candidateGrid=Descendants((DependencyObject)content.Content).OfType<DataGrid>().First(g=>g.Columns.Any(c=>Equals(c.Header,"作品")));
            var searchHeight=candidateGrid.ActualHeight;candidateGrid.SelectedIndex=0;while(operation is not null)await Task.Delay(50,ct.Token);Layout();
            var episodeGrid=Descendants((DependencyObject)content.Content).OfType<DataGrid>().First(g=>g.Columns.Any(c=>Equals(c.Header,"剧集标题")));
            var filesHeight=matchingFiles.ActualHeight;var episodesHeight=episodeGrid.ActualHeight;
            matchingFiles.ItemsSource=new[]{new MatchFile(123456,"布局验证文件.mkv","","layout-verification-only")};matchingFiles.SelectedIndex=0;episodeGrid.SelectedIndex=0;Layout();
            FindButton("逐一配对 → 计划").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout();
            result["SearchResultsHeight"]=searchHeight;result["EpisodesHeight"]=episodesHeight;result["PlanDoesNotResizeLists"]=Math.Abs(matchingFiles.ActualHeight-filesHeight)<1&&Math.Abs(episodeGrid.ActualHeight-episodesHeight)<1;
            result["PlanStagedWithoutSubmitting"]=Descendants((DependencyObject)content.Content).OfType<Button>().Any(b=>Equals(b.Content,"查看计划（1）"));
            FindButton("← 返回搜索结果").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout();result["ReturnedToSearchResults"]=candidateGrid.IsVisible||candidateGrid.ActualHeight==searchHeight;
            if(searchHeight<180||episodesHeight<180||result["PlanDoesNotResizeLists"] is not true||result["PlanStagedWithoutSubmitting"] is not true)throw new InvalidOperationException("matching_stage_layout_failed");
            result["NoWindowShown"]=!IsVisible;return rows.Count>0?0:1;
        }
        catch(Exception e){result["Error"]=e.GetType().Name;if(System.Text.RegularExpressions.Regex.IsMatch(e.Message,@"^[a-z_]+$"))result["FailureCode"]=e.Message;return 1;}
        finally{await sidecar.DisposeAsync();result["SidecarStopped"]=!sidecar.Running;Directory.CreateDirectory(output);Files.AtomicText(Path.Combine(output,"real-ui.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}),true);}
    }
}
