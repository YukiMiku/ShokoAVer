using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private static Border CollectionHero(bool adult,TextBlock count)
    {
        var title=Ui.Text(adult?"私人收藏":"全年龄收藏",22);title.Margin=new Thickness(0,0,0,6);count.Margin=new Thickness(0);var text=Ui.Col(title,count);
        return new Border{Child=text,Margin=new Thickness(0,0,0,16)};
    }
}
