using System.Text.Json;
using System.Windows;
using ShokoAver.Core;
namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    internal async Task<int> VerifyCleanStartAsync(string output)
    {
        var report=new Dictionary<string,object?>();using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try{await InitializeAsync(timeout.Token);report["ImportFolders"]=(await shoko.AllAsync("ImportFolder",timeout.Token)).Length;report["Series"]=(await shoko.AllAsync("Series",timeout.Token)).Length;report["JavMovies"]=javLibrary.All().Count();var settings=await shoko.SendAsync("Settings",ct:timeout.Token);report["AniDbCredentialsEmpty"]=settings.Text("AniDb","Username")==""&&settings.Text("AniDb","Password")=="";report["TmdbUserKeyEmpty"]=settings.Text("TMDB","UserApiKey")=="";report["ProxyEmpty"]=data.Settings.ProxyProtected=="";report["FreshLocalAuthentication"]=LocalData.Unprotect(data.Settings.Credentials).Length>0;report["LoopbackOnly"]=shoko.Address.IsLoopback;report["DialogPolicy"]="Owned child windows; taskbar disabled. Foreground transitions require interactive verification.";report["NoWindowShown"]=!IsVisible;
        IEnumerable<DependencyObject> Walk(DependencyObject n){yield return n;foreach(var v in LogicalTreeHelper.GetChildren(n).OfType<DependencyObject>())foreach(var x in Walk(v))yield return x;}
        var guide=Walk((DependencyObject)content.Content).OfType<System.Windows.Controls.Button>().FirstOrDefault(b=>Equals(b.Content,"知道了，进入资源库"));
        report["FirstRunGuideVisible"]=guide is not null;
        report["GuideAlreadyCompleted"]=data.Settings.FirstRunGuideCompleted;
        if(guide is not null){guide.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));report["GuideCompletionSaved"]=data.Settings.FirstRunGuideCompleted;}
        report["SafeImportSettings"]=settings.At("Plugins","Renamer","MoveOnImport").ValueKind==JsonValueKind.False&&settings.At("Plugins","Renamer","RelocateOnImport").ValueKind==JsonValueKind.False;

        return (int)report["Series"]! ==0&&(int)report["ImportFolders"]! ==0&&(bool)report["AniDbCredentialsEmpty"]!&&(bool)report["TmdbUserKeyEmpty"]!&&(bool)report["ProxyEmpty"]!&&(bool)report["LoopbackOnly"]!&&(bool)report["SafeImportSettings"]!&&((bool)report["FirstRunGuideVisible"]!||(bool)report["GuideAlreadyCompleted"]!) ? 0:1;}
        catch(Exception e){report["ErrorType"]=e.GetType().Name;return 1;}
        finally{await sidecar.DisposeAsync();report["SidecarStopped"]=!sidecar.Running;System.IO.Directory.CreateDirectory(output);Files.AtomicText(System.IO.Path.Combine(output,"clean-start.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}),true);}
    }
}
