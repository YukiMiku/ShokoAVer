using System.IO;
using System.Windows;
using System.Windows.Media;
namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private readonly Dictionary<string,ImageSource?> themeImages=new();
    private string activeArtwork="library";
    private void ApplyThemeArtwork()
    {
        var dark=data.Settings.DarkTheme;var r=Application.Current.Resources;
        if(SystemParameters.HighContrast){r["WindowArtwork"]=SystemColors.WindowBrush;r["WindowShade"]=Brushes.Transparent;return;}

        foreach(var key in new[]{"cinema","archive","scrape","kodi"})
        {
            var file=(dark?"midnight-":"daylight-")+key+".png";if(!themeImages.TryGetValue(file,out var bitmap)){bitmap=Ui.Bitmap(Path.Combine(AppContext.BaseDirectory,"assets",file),1800);themeImages[file]=bitmap;}
            if(key=="cinema")r["CinemaArtwork"]=bitmap;
            r["ArtworkBrush-"+key]=new ImageBrush(bitmap){Stretch=Stretch.UniformToFill,AlignmentX=AlignmentX.Right};
        }
        var selected=activeArtwork switch{"import"=>"archive","scrape"=>"scrape","kodi"=>"kodi",_=>"cinema"};r["WindowArtwork"]=r["ArtworkBrush-"+selected];
        r["WindowShade"]=new LinearGradientBrush(new GradientStopCollection{new(dark?Color.FromArgb(235,12,15,27):Color.FromArgb(225,247,244,237),0),new(dark?Color.FromArgb(160,12,15,27):Color.FromArgb(120,247,244,237),.6),new(dark?Color.FromArgb(100,12,15,27):Color.FromArgb(75,247,244,237),1)},new Point(0,1),new Point(1,0));
        r["TableRow"]=new SolidColorBrush(dark?Color.FromArgb(40,13,17,31):Color.FromArgb(40,255,253,247));r["TableHeader"]=new SolidColorBrush(dark?Color.FromArgb(85,13,17,31):Color.FromArgb(85,255,253,247));
        r["InputSurface"]=new SolidColorBrush(dark?Color.FromArgb(225,13,17,31):Color.FromArgb(230,249,247,241));
        r["ControlSurface"]=new LinearGradientBrush(dark?Color.FromRgb(42,47,67):Color.FromRgb(255,254,249),dark?Color.FromRgb(27,32,49):Color.FromRgb(237,233,223),90);
        r["ArtworkTitle"]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark?"#F5F3ED":"#243145"));
        r["ArtworkMuted"]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark?"#B4C0D2":"#536176"));
        r["ArtworkAccent"]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark?"#EBC88B":"#715018"));
        r["ArtworkShade"]=new LinearGradientBrush(dark?Color.FromArgb(210,14,18,32):Color.FromArgb(200,249,247,240),dark?Color.FromArgb(15,14,18,32):Color.FromArgb(10,249,247,240),0);
    }
}
