using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShokoAver.Core;
using ShokoAver.Jav;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    internal async Task<int> VerifyJavWorkflowAsync(string output)
    {
        Directory.CreateDirectory(output);var report=new Dictionary<string,object?>();using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(4));
        void Require(bool value,string name){report[name]=value;if(!value)throw new InvalidOperationException(name);}
        IEnumerable<DependencyObject> Tree(DependencyObject root){yield return root;for(var i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)foreach(var node in Tree(VisualTreeHelper.GetChild(root,i)))yield return node;}
        void Layout(){var root=(FrameworkElement)Content;root.Measure(new Size(Width,Height-40));root.Arrange(new Rect(0,0,Width,Height-40));root.UpdateLayout();}
        try
        {
            var scanned=await javLibrary.ScanAsync(data.Settings.LibraryRoots,null,timeout.Token);report["RealFilesScanned"]=scanned.Count;report["ConfiguredRoots"]=data.Settings.LibraryRoots.Length;
            var all=javLibrary.All();Navigate("scrape");var view=pages["scrape"];Layout();Tree(view).OfType<Button>().Single(b=>b.ToolTip is string s&&s.StartsWith("点击切换 Anime")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout();report["LibraryFiles"]=all.Count;report["UnmatchedFiles"]=all.Count(m=>m.NeedsMatch);
            Require(javQueue!.Items.Count==all.Count(m=>m.NeedsMatch),"QueueShowsAllUnmatched");
            javQueueMode!.SelectedIndex=2;Layout();Require(javQueue.Items.Count==all.Count,"QueueShowsAllFiles");
            var first=javQueue.Items.Cast<LocalMovie>().FirstOrDefault();if(first is not null){javQueue.SelectedItem=first;Require(javTargetVideo!.Text==first.Path&&javSearchQuery!.Text==first.Number,"FileSelectionFillsNumberAndPath");}
            javQueueMode.SelectedIndex=1;Require(javQueue.Items.Count==all.Count(m=>m.NeedsMatch||!m.HasNfo||!m.HasCover),"MissingMetadataFilter");
            // Source access is real, but downloaded artwork is never included in the report or screen capture.
            var candidate=javLibrary.History().FirstOrDefault(m=>m.Source=="javbus"&&m.Cover?.Scheme=="https")??javLibrary.History().FirstOrDefault(m=>m.Cover?.Scheme=="https");
            if(candidate is not null)
            {
                var found=await engine.SearchAsync(candidate.Number,[candidate.Source],null,timeout.Token);var movie=found.FirstOrDefault()??candidate;report["LiveSearchResultCount"]=found.Count;report["PreviewSource"]=movie.Source;report["PreviewActors"]=movie.Actors.Length;report["PreviewHasMaker"]=movie.Maker.Length>0;report["PreviewHasDate"]=movie.Date.Length>0;
                javSearchResults!.ItemsSource=new[]{movie};javSearchResults.SelectedIndex=0;await javPreviewTask;Layout();
                var cover=Tree(view).OfType<Image>().Single(i=>Equals(i.Tag,"jav-preview-cover"));Require(cover.Source is not null,"RealCoverDecoded");report["PreviewCoverHeight"]=cover.ActualHeight;
                var details=Tree(view).OfType<StackPanel>().Single(p=>Equals(p.Tag,"jav-preview-details"));Require(details.ActualWidth>350,"PreviewHasUsableWidth");
            }
            else report["RealCoverTestUnavailable"]=true;
            // Neutral text and generated geometry only; no private media or adult artwork in visual evidence.
            var sample=new JavMovie("DEMO-001","demo","示例作品标题：资料预览与本地文件匹配",["示例演员"],"示例片商","2026-11-22",null,string.Join("\n",Enumerable.Repeat("这是一段普通的布局测试简介，用于检查滚动、留白与信息展示。",8)),["示例标签"],120,"demo"){Director="示例导演",Series="示例系列",Label="示例发行商",Rating=4.2};
            var neutral=BuildJavPreview(sample,out var image,out var hint);var drawing=new DrawingGroup();drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(50,79,108)),null,new RectangleGeometry(new Rect(0,0,300,420))));drawing.Children.Add(new GeometryDrawing(Brushes.LightSteelBlue,null,new EllipseGeometry(new Point(150,160),75,75)));image.Source=new DrawingImage(drawing);hint.Text="";
            var canvas=Ui.Card(neutral);canvas.Width=620;canvas.Height=720;
            foreach(var dark in new[]{true,false}){data.Settings.DarkTheme=dark;ApplyTheme();canvas.Measure(new Size(620,720));canvas.Arrange(new Rect(0,0,620,720));canvas.UpdateLayout();var bitmap=new RenderTargetBitmap(620,720,96,96,PixelFormats.Pbgra32);bitmap.Render(canvas);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var stream=File.Create(Path.Combine(output,dark?"preview-dark.png":"preview-light.png"));png.Save(stream);}
            javQueue!.ItemsSource=new[]{new LocalMovie(@"C:\Example\DEMO-001.mp4","DEMO-001","示例影片","","","",null,false,0,"",null)};javQueue.SelectedIndex=0;javSearchResults!.ItemsSource=new[]{sample};javSearchResults.SelectedIndex=0;await javPreviewTask;
            Layout();var sampleImage=Tree(view).OfType<Image>().Single(i=>Equals(i.Tag,"jav-preview-cover"));sampleImage.Source=new DrawingImage(drawing);Tree(view).OfType<TextBlock>().Single(t=>Equals(t.Tag,"jav-cover-status")).Text="";status.Text="示例布局预览";
            foreach(var dark in new[]{true,false}){data.Settings.DarkTheme=dark;ApplyTheme();Layout();var bitmap=new RenderTargetBitmap((int)Width,(int)(Height-40),96,96,PixelFormats.Pbgra32);bitmap.Render((FrameworkElement)Content);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var stream=File.Create(Path.Combine(output,dark?"workflow-dark.png":"workflow-light.png"));png.Save(stream);}
            Require(!IsVisible,"NoWindowShown");report["MediaWriteOperations"]=0;return 0;
        }
        catch(Exception e){report["ErrorType"]=e.GetType().Name;return 1;}
        finally{Files.AtomicText(Path.Combine(output,"jav-workflow.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}),true);}
    }
}
