using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace ShokoAver.Desktop;
internal static partial class Ui
{
    public static Border PageHeader(string title,string subtitle,string label)
    {
        var heading=Text(title,24);heading.Margin=new Thickness(0,0,0,3);heading.ToolTip=label;var desc=Text(subtitle,12,true);desc.Margin=new Thickness(0);return new Border{Child=Col(heading,desc),Margin=new Thickness(0,0,0,12)};
    }
    public static UIElement SettingsWorkspace(StackPanel source)
    {
        var cards=source.Children.OfType<Border>().ToArray();source.Children.Clear();var page=new DockPanel();var head=PageHeader("设置","连接、来源与本地应用偏好","PREFERENCES");DockPanel.SetDock(head,Dock.Top);page.Children.Add(head);
        var nav=new StackPanel{Width=170,Margin=new Thickness(0,0,22,0)};var host=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};var buttons=new List<Button>();
        var labels=new[]{"本地服务与 AniDB","JAV 来源与写入","来源账户与安全","服务维护","外观与本机数据"};var index=0;
        foreach(var card in cards){card.VerticalAlignment=VerticalAlignment.Top;var title=labels[Math.Min(index++,labels.Length-1)];var button=Button(title,()=>{});button.HorizontalContentAlignment=HorizontalAlignment.Left;button.Padding=new Thickness(12,16,12,16);button.Content=new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap};button.Click+=(_,_)=>{foreach(var b in buttons)b.SetResourceReference(Control.BackgroundProperty,b==button?"Selection":"Panel");host.Content=new ScrollViewer{Content=card,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};};nav.Children.Add(button);buttons.Add(button);}
        var body=new DockPanel();DockPanel.SetDock(nav,Dock.Left);body.Children.Add(nav);body.Children.Add(host);page.Children.Add(body);if(buttons.Count>0)buttons[0].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));return page;
    }
}

