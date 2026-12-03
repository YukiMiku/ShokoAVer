using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ShokoAver.Core;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private static Image EpisodeThumbnail()=>new(){Height=180,Stretch=Stretch.UniformToFill,VerticalAlignment=VerticalAlignment.Top,Tag="episode-thumbnail"};
    private static Grid EpisodeSummary(JsonElement episode,Image image,UIElement? actions=null)
    {
        var grid=new Grid{Height=244,Tag="episode-summary"};grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0.42,GridUnitType.Star)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0.58,GridUnitType.Star)});
        var placeholder=Ui.Text("暂无单集缩略图",12,true);placeholder.HorizontalAlignment=HorizontalAlignment.Center;placeholder.VerticalAlignment=VerticalAlignment.Center;
        var picture=new Grid();picture.Children.Add(placeholder);picture.Children.Add(image);
        var frame=new Border{Child=picture,Height=180,MaxWidth=320,VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Stretch,CornerRadius=new CornerRadius(8),ClipToBounds=true};frame.SetResourceReference(Border.BackgroundProperty,"Background");grid.Children.Add(frame);
        var text=new Grid{Margin=new Thickness(22,0,0,0)};Grid.SetColumn(text,1);grid.Children.Add(text);
        text.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});text.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});text.RowDefinitions.Add(new RowDefinition());text.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        var title=Ui.Text($"第 {episode.Int("Number")} 集 · {episode.Text("Name")}",18);title.MaxHeight=54;title.TextTrimming=TextTrimming.CharacterEllipsis;title.ToolTip=title.Text;text.Children.Add(title);
        var duration=TimeSpan.TryParse(episode.Text("Duration"),out var time)?$"{Math.Round(time.TotalMinutes)} 分钟":episode.Text("Duration");
        var meta=Ui.Text(episode.Text("AniDB","AirDate")+"   "+duration+"   "+(episode.Int("Size")>0?"有文件":"缺失文件"),12,true);meta.MaxHeight=34;Grid.SetRow(meta,1);text.Children.Add(meta);
        var description=Ui.Scroll(Ui.Text(string.IsNullOrWhiteSpace(episode.Text("Description"))?"暂无简介":episode.Text("Description"),13));description.Tag="episode-description";description.Focusable=true;description.Margin=new Thickness(0,0,0,8);Grid.SetRow(description,2);text.Children.Add(description);
        if(actions is not null){Grid.SetRow(actions,3);text.Children.Add(actions);}return grid;
    }
}
