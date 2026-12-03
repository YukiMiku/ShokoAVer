using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using ShokoAver.Jav;

namespace ShokoAver.Desktop;
internal static partial class Ui
{
    public static TextBlock Text(string text, double size = 14, bool muted = false) { var t = new TextBlock { Text = text, FontSize = size, FontWeight=size>=18?FontWeights.SemiBold:FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) }; t.SetResourceReference(TextBlock.ForegroundProperty, muted ? "Muted" : "Text"); return t; }
    public static TextBox Input(string value = "", double width = 250) { return new TextBox { Text = value, Width = width, HorizontalAlignment = HorizontalAlignment.Left }; }
    public static Button Button(string text, Action action) { var b = new Button { Content = text }; if(text.StartsWith("保存")||text.StartsWith("确认")||text.StartsWith("生成计划")||text.StartsWith("搜索")||text.StartsWith("扫描全部")||text.StartsWith("使用此")) { b.SetResourceReference(Control.BackgroundProperty,"Accent");b.SetResourceReference(Control.ForegroundProperty,"OnAccent");b.SetResourceReference(Control.BorderBrushProperty,"Accent"); } b.Click += (_, _) => action(); return b; }
    public static StackPanel Row(params UIElement[] children) { var p = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var c in children) p.Children.Add(c); return p; }
    public static WrapPanel Wrap(params UIElement[] children) { var p = new WrapPanel(); foreach (var c in children) p.Children.Add(c); return p; }
    public static StackPanel Col(params UIElement[] children) { var p = new StackPanel(); foreach (var c in children) p.Children.Add(c); return p; }
    public static Border Card(params UIElement[] children) { var b = new Border { Child = children.Length == 1 ? children[0] : Col(children), Padding = new Thickness(16), CornerRadius = new CornerRadius(16), BorderThickness=new Thickness(1), Margin = new Thickness(0, 0, 0, 16) }; b.SetResourceReference(Border.BackgroundProperty, "Panel");b.SetResourceReference(Border.BorderBrushProperty,"Line"); return b; }
    public static ScrollViewer Scroll(UIElement child) => new() { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    public static ComboBox Choice(params string[] values) { var c = new ComboBox { ItemsSource = values, SelectedIndex = 0 }; return c; }
    public static DataGrid Table(params (string Title, string Field, double Width)[] columns) { var d = new DataGrid();var style=new Style(typeof(DataGrid),(Style)Application.Current.FindResource(typeof(DataGrid)));var empty=new Trigger{Property=ItemsControl.HasItemsProperty,Value=false};empty.Setters.Add(new Setter(Control.BackgroundProperty,EmptyTableBrush()));style.Triggers.Add(empty);d.Style=style; foreach (var c in columns) d.Columns.Add(new DataGridTextColumn { Header = c.Title, Binding = new Binding(c.Field), MinWidth=c.Width<=0?220:Math.Min(75,c.Width),Width = c.Width <= 0 ? new DataGridLength(1, DataGridLengthUnitType.Star) : new DataGridLength(c.Width) }); return d; }
    public static string? PickFolder(Window owner) { var d = new OpenFolderDialog { Title = "选择媒体目录" }; return d.ShowDialog(owner) == true ? d.FolderName : null; }
    public static string? PickFile(Window owner, string filter = "所有文件|*.*") { var d = new OpenFileDialog { Filter = filter }; return d.ShowDialog(owner) == true ? d.FileName : null; }
    public static string? SaveFile(Window owner, string file, string filter) { var d = new SaveFileDialog { FileName = file, Filter = filter }; return d.ShowDialog(owner) == true ? d.FileName : null; }
    public static ImageSource? Bitmap(string? path,int decodeWidth=500) { if (path is null || !File.Exists(path)) return null; try { var bytes = File.ReadAllBytes(path); if (bytes.Length >= 12 && System.Text.Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP") bytes = JavWriter.ToJpeg(bytes); using var stream = new MemoryStream(bytes); var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = stream; b.DecodePixelWidth = decodeWidth; b.EndInit(); b.Freeze(); return b; } catch (Exception e) when (e is IOException or NotSupportedException or ArgumentException) { return null; } }
    public static bool Confirm(Window owner, string message, string title = "确认操作") => MessageBox.Show(owner, message, title, MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) == MessageBoxResult.OK;
    public static Window Dialog(Window owner, string title, UIElement content, double width = 850, double height = 650) { var area=SystemParameters.WorkArea;var w=Math.Min(width,Math.Max(500,area.Width-64));var h=Math.Min(height,Math.Max(350,area.Height-64));var dialog=new Window { Owner = owner, ShowInTaskbar=false, Title = title,WindowStyle=WindowStyle.SingleBorderWindow,ResizeMode=ResizeMode.CanResize, Content = new Border { Child = content, Padding = new Thickness(24) }, Width = w, Height = h, MinWidth = Math.Min(600,w), MinHeight = Math.Min(400,h), WindowStartupLocation = WindowStartupLocation.CenterOwner };var previous=owner.WindowState;var returnFocus=false;dialog.Activated+=(_,_)=>{if(owner.WindowState!=WindowState.Minimized)previous=owner.WindowState;};dialog.Closing+=(_,_)=>returnFocus=dialog.IsActive;dialog.Closed+=(_,_)=>{if(returnFocus&&owner.IsVisible){if(owner.WindowState==WindowState.Minimized)owner.WindowState=previous;owner.Activate();}};return dialog; }
}


