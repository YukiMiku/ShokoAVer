using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
namespace ShokoAver.Desktop;
internal static partial class Ui
{
    // Original scalable theme glyphs: film frames, media archive, optical scan, splice, aperture.
    public static FrameworkElement ThemeIcon(string key,double size=20)
    {
        var geometry=key switch{
            "library"=>"M2,3 L22,3 22,21 2,21 Z M7,3 L7,21 M17,3 L17,21 M2,8 L7,8 M2,16 L7,16 M17,8 L22,8 M17,16 L22,16 M10,8 L15,12 10,16 Z",
            "import"=>"M3,7 L10,7 12,10 22,10 20,21 2,21 Z M4,4 L19,4 19,7 M7,1 L22,1 22,6",
            "scrape"=>"M2,8 L2,2 8,2 M16,2 L22,2 22,8 M22,16 L22,22 16,22 M8,22 L2,22 2,16 M7,12 A5,5 0 1 1 17,12 A5,5 0 1 1 7,12 M0,12 L24,12",
            "kodi"=>"M3,2 L21,2 21,22 3,22 Z M3,7 L21,7 M3,17 L21,17 M8,2 L8,7 M16,2 L16,7 M8,17 L8,22 M16,17 L16,22 M9,10 L15,10 15,14 9,14 Z",
            _=>"M12,1 L21,6 21,18 12,23 3,18 3,6 Z M8,12 A4,4 0 1 1 16,12 A4,4 0 1 1 8,12"};
        var path=new System.Windows.Shapes.Path{Data=Geometry.Parse(geometry),StrokeThickness=1.4,StrokeLineJoin=PenLineJoin.Round,Stretch=Stretch.Uniform,Width=size,Height=size};path.SetResourceReference(Shape.StrokeProperty,"Accent");return path;
    }
    public static Border EmptyState(string title,string subtitle,string key="import")
    {
        var icon=ThemeIcon(key,44);icon.HorizontalAlignment=HorizontalAlignment.Center;icon.Margin=new Thickness(0,0,0,18);
        var t=Text(title,18);t.TextAlignment=TextAlignment.Center;var sub=Text(subtitle,12,true);sub.TextAlignment=TextAlignment.Center;
        var panel=Col(icon,t,sub);return new Border{Child=panel,Padding=new Thickness(20,36,20,30),Opacity=.8};
    }
    public static Brush EmptyTableBrush()
    {
        var group=new DrawingGroup();var pen=new Pen(new SolidColorBrush(Color.FromArgb(45,145,161,192)),1);
        group.Children.Add(new GeometryDrawing(null,pen,Geometry.Parse("M12,0 L108,0 120,12 120,68 108,80 12,80 0,68 0,12 Z M12,18 L108,18 M12,62 L108,62 M48,28 L73,40 48,52 Z")));
        return new DrawingBrush(group){Stretch=Stretch.Uniform,Viewport=new Rect(.42,.4,.16,.2),ViewportUnits=BrushMappingMode.RelativeToBoundingBox,AlignmentX=AlignmentX.Center,AlignmentY=AlignmentY.Center};
    }
}
