using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShokoAver.Core;
using ShokoAver.Jav;
using SkiaSharp;
namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    internal async Task<int> VerifyVisualRefreshAsync(string output)
    {
        IEnumerable<DependencyObject> Tree(DependencyObject node){yield return node;for(var i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Tree(VisualTreeHelper.GetChild(node,i)))yield return child;}
        Directory.CreateDirectory(output);var result=new Dictionary<string,object?>();var metrics=new Dictionary<string,object>();result["Viewports"]=metrics;
        try
        {
            for(var i=0;i<24;i++)
            {
                var file=Path.Combine(output,$"neutral-cover-{i}.jpg");using var bitmap=new SKBitmap(400,560);using(var canvas=new SKCanvas(bitmap)){canvas.Clear(new SKColor((byte)(30+i*15),45,(byte)(90+i*16)));using var paint=new SKPaint{IsAntialias=true,Color=new SKColor(190,209,245,180)};canvas.DrawCircle(280,150,90,paint);paint.Color=new SKColor(67,(byte)(110+i*12),156);using var mountain=new SKPath();mountain.MoveTo(0,420);mountain.LineTo(180,190+i*20);mountain.LineTo(400,420);mountain.LineTo(400,560);mountain.LineTo(0,560);canvas.DrawPath(mountain,paint);}using var image=SKImage.FromBitmap(bitmap);using var encoded=image.Encode(SKEncodedImageFormat.Jpeg,92);File.WriteAllBytes(file,encoded.ToArray());
                var title=new[]{"山海之间","夜航","雨后的城市","星河来信","远方的夏天","寻光记"}[i%6];var movie=new JavMovie("DEMO-00"+i,"demo",title,["示例演员"],"示例工作室","2026-11-22",null,"一段关于旅行、相遇与成长的故事。这些中性示例用于检验新版界面的排版、配色与背景可读性。",["剧情","旅行"],100,"demo");
                jav.All.Add(new LibraryItem{Title=title,Subtitle="示例收藏 · 2026",Movie=new LocalMovie(Path.Combine(output,$"DEMO-00{i}.mp4"),movie.Number,title,"示例演员","示例工作室","2026-11-22",file,true,0,"",movie),Audience=Audience.Adult,Image=Ui.Bitmap(file)});
            }
            jav.Loaded=true;data.Settings.JavPartition=true;partitionView.Content=jav.View;FilterLibrary(jav);
            // Apply the same background composition used for both Anime and JAV details.
            var item=jav.All[0];Appearances.Import(DetailKey(item),File.ReadAllBytes(item.Movie!.Poster!));
            void Capture(string name){var root=(FrameworkElement)Content;root.Measure(new Size(Width,Height-40));root.Arrange(new Rect(0,0,Width,Height-40));root.UpdateLayout();var bitmap=new RenderTargetBitmap((int)Width,(int)(Height-40),96,96,PixelFormats.Pbgra32);bitmap.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(Path.Combine(output,name));png.Save(file);metrics[name]=new{ClientHeight=Height-40,DetailContentHeight=name.StartsWith("detail")?activeDetailBody?.ActualHeight:null,MatchingFilesHeight=name.StartsWith("scrape")?matchingFiles.ActualHeight:(double?)null,KodiTableHeight=name.StartsWith("kodi")?kodiTable.ActualHeight:(double?)null};}
            Width=1440;Height=940;var captures=new List<string>();
            foreach(var dark in new[]{true,false}){data.Settings.DarkTheme=dark;ApplyTheme();ReturnToLibraryCollection();status.Text="界面预览 · 示例收藏";Capture(dark?"library-dark.png":"library-light.png");await ShowLibraryDetailAsync(jav,item,lifetime.Token);Capture(dark?"detail-dark.png":"detail-light.png");if(Application.Current.Resources["WindowArtwork"] is not DrawingBrush)throw new InvalidOperationException("detail_not_window_background");result["DetailReplacesWindowArtwork"]=true;foreach(var key in new[]{"import","scrape","kodi","settings"}){Navigate(key);var name=key+(dark?"-dark.png":"-light.png");Capture(name);captures.Add(name);if(key=="kodi"){var config=Tree((DependencyObject)content.Content).OfType<Expander>().First(x=>x.Header.ToString()!.StartsWith("01"));config.IsExpanded=false;Capture(dark?"kodi-plan-dark.png":"kodi-plan-light.png");config.IsExpanded=true;}if(key=="scrape"){var toggle=Tree((DependencyObject)content.Content).OfType<Button>().First(b=>Equals(b.Content,"● Anime   / JAV"));toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Capture(dark?"jav-dark.png":"jav-light.png");toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}}}
            result["WorkspacePreviews"]=captures;
            data.Settings.DarkTheme=true;ApplyTheme();Width=960;Height=720;Navigate("scrape");Capture("scrape-compact.png");Navigate("settings");Capture("settings-compact.png");ReturnToLibraryCollection();await ShowLibraryDetailAsync(jav,item,lifetime.Token);Capture("detail-compact.png");result["CompactWindowRendered"]=true;

            ReturnToLibraryCollection();Capture("library-compact.png");var libraryScroll=(ScrollViewer)pages["library"];libraryScroll.ScrollToVerticalOffset(240);((FrameworkElement)Content).UpdateLayout();result["LibraryWholePageScroll"]=libraryScroll.ScrollableHeight>0&&libraryScroll.VerticalOffset>0;var beforeWheel=libraryScroll.VerticalOffset;jav.Items.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,-120){RoutedEvent=UIElement.PreviewMouseWheelEvent});((FrameworkElement)Content).UpdateLayout();result["WheelOverPostersScrollsWholePage"]=libraryScroll.VerticalOffset>beforeWheel;result["PosterInnerScrollDisabled"]=ScrollViewer.GetVerticalScrollBarVisibility(jav.Items)==ScrollBarVisibility.Disabled;if(result["LibraryWholePageScroll"] is not true)throw new InvalidOperationException("library_scroll_failed");
            result["CustomDetailBackgroundVisible"]=detailBackdrop?.Source is not null;result["OtherWorkUnchanged"]=Appearances.Read(DetailKey(jav.All[1])).Image is null;result["BothThemesRendered"]=true;result["NoWindowShown"]=!IsVisible;return result["CustomDetailBackgroundVisible"] is true?0:1;
        }
        catch(Exception e){result["ErrorType"]=e.GetType().Name;return 1;}
        finally{Files.AtomicText(Path.Combine(output,"visual-ui.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}),true);}
    }
}




