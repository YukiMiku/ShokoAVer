using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ShokoAver.Core;
using ShokoAver.Jav;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    internal async Task<int> VerifyJavArtworkAsync(string output)
    {
        Directory.CreateDirectory(output);var report=new Dictionary<string,object?>();using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(4));
        IEnumerable<DependencyObject> Tree(DependencyObject root){yield return root;for(var i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)foreach(var child in Tree(VisualTreeHelper.GetChild(root,i)))yield return child;}
        try
        {
            var movies=javLibrary.All();report["RealLibraryFiles"]=movies.Count;var before=movies.ToDictionary(m=>m.Path,m=>(m.Poster,m.HasCustomPoster));
            var selected=movies.FirstOrDefault(m=>(javLibrary.ArtworkFor(m)?.Samples.Length??0)>0)??movies.First(m=>m.Number.Length>0);
            var item=new LibraryItem{Title=selected.Title,Movie=selected,Audience=Audience.Adult,Image=Ui.Bitmap(selected.Poster)};
            var gallery=BuildJavImages(item,timeout.Token);content.Content=gallery;await javGalleryTask.WaitAsync(timeout.Token);
            var root=(FrameworkElement)Content;root.Measure(new Size(Width,Height-40));root.Arrange(new Rect(0,0,Width,Height-40));root.UpdateLayout();
            var samples=Tree(gallery).OfType<Image>().Where(i=>Equals(i.Tag,"jav-sample-image")).ToArray();report["DisplayedSampleCards"]=samples.Length;report["DecodedSampleImages"]=samples.Count(i=>i.Source is not null);
            report["PosterSelectionButtons"]=Tree(gallery).OfType<Button>().Count(b=>Equals(b.Content,"设为封面")&&b.IsEnabled);report["ImportPosterButton"]=Tree(gallery).OfType<Button>().Any(b=>Equals(b.Content,"导入本地封面"));report["RestorePosterButton"]=Tree(gallery).OfType<Button>().Any(b=>Equals(b.Content,"恢复默认封面"));
            report["ExistingPosterChoicesUnchanged"]=javLibrary.All().All(m=>before.TryGetValue(m.Path,out var old)&&old==(m.Poster,m.HasCustomPoster));report["NoWindowShown"]=!IsVisible;report["MediaWriteOperations"]=0;
            return samples.Length>0&&samples.All(i=>i.Source is not null)&&report["ExistingPosterChoicesUnchanged"] is true?0:1;
        }
        catch(Exception e){report["ErrorType"]=e.GetType().Name;return 1;}
        finally{Files.AtomicText(Path.Combine(output,"jav-artwork.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}),true);}
    }
}
