using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ShokoAver.Core;
using ShokoAver.Jav;
namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private DetailAppearanceStore Appearances=>new(Path.Combine(data.Root,"appearance"));
    private string DetailKey(LibraryItem item)=>item.Movie is {} m?"jav:"+Path.GetFullPath(m.Path).ToUpperInvariant():"anime:"+data.Settings.ShokoAddress+"|"+data.Settings.DataRoot+"|"+item.Id;
    private Image? detailBackdrop;
    private LibraryItem? backdropItem;
    private ImageSource? defaultBackdrop;
    private Grid WrapDetailPage(LibraryItem item,UIElement page)
    {
        backdropItem=item;defaultBackdrop=item.Image;
        var surface=new Grid{ClipToBounds=true,Background=Brushes.Transparent};
        detailBackdrop=new Image{Stretch=Stretch.UniformToFill,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
        surface.Children.Add(new Border{Child=page,Padding=new Thickness(12),CornerRadius=new CornerRadius(20)});ApplyDetailBackdrop();return surface;
    }
    private void ApplyDetailBackdrop()
    {
        if(backdropItem is null||detailBackdrop is null)return;var settings=Appearances.Read(DetailKey(backdropItem));
        detailBackdrop.Source=settings.Hidden||SystemParameters.HighContrast?null:Ui.Bitmap(settings.Image,1600)??defaultBackdrop;detailBackdrop.Opacity=settings.Strength;
        var resources=Application.Current.Resources;
        var drawing=new DrawingGroup();drawing.Children.Add(new GeometryDrawing((Brush)resources["Background"],null,new RectangleGeometry(new Rect(0,0,1600,900))));
        if(detailBackdrop.Source is {} source){var brush=new ImageBrush(source){Stretch=Stretch.UniformToFill,Opacity=settings.Strength};drawing.Children.Add(new GeometryDrawing(brush,null,new RectangleGeometry(new Rect(0,0,1600,900))));}
        resources["WindowArtwork"]=new DrawingBrush(drawing){Stretch=Stretch.UniformToFill};resources["WindowShade"]=Brushes.Transparent;
    }
    private async Task ReadDefaultBackdropAsync(LibraryItem item,CancellationToken ct)
    {
        try
        {
            ImageSource? image=null;
            if(item.Movie is {} m){var art=javLibrary.ArtworkFor(m);var candidate=art?.Samples.FirstOrDefault();if(candidate is not null)image=Ui.Bitmap(await CacheJavImageAsync(candidate,art,ct),1600);}
            else{var refs=await shoko.SendAsync($"Series/{item.Id}/Images",ct:ct);var rows=refs.At("Backdrops").Rows();var selected=rows.FirstOrDefault(r=>r.At("Preferred").ValueKind==System.Text.Json.JsonValueKind.True);if(selected.ValueKind==System.Text.Json.JsonValueKind.Undefined)selected=rows.FirstOrDefault();if(selected.ValueKind!=System.Text.Json.JsonValueKind.Undefined)image=Ui.Bitmap(await shoko.ImageAsync(selected,ct),1600);}
            if(ReferenceEquals(libraryDetailItem,item)&&image is not null){defaultBackdrop=image;if(ReferenceEquals(backdropItem,item))ApplyDetailBackdrop();}
        }
        catch(Exception e)when(e is OperationCanceledException or IOException or System.Net.Http.HttpRequestException or ShokoApiException or JavSourceException or InvalidOperationException){}
    }
    private void SaveDetailBackground(LibraryItem item,string path)
    {
        if(new FileInfo(path).Length>20*1024*1024)throw new ArgumentException("背景图片不能超过 20 MB。");Appearances.Import(DetailKey(item),JavWriter.ToJpeg(File.ReadAllBytes(path)));if(ReferenceEquals(backdropItem,item))ApplyDetailBackdrop();status.Text="已保存这部作品的详情背景。";
    }
    private void EditDetailBackground(LibraryItem item)
    {
        var key=DetailKey(item);var previous=Appearances.Read(key);var draft=previous;byte[]? selected=null;
        var preview=new Image{Height=180,Stretch=Stretch.Uniform,Source=Ui.Bitmap(previous.Image)??defaultBackdrop};
        var strength=new Slider{Minimum=.1,Maximum=.8,Value=previous.Strength,Margin=new Thickness(0,8,0,18)};var hide=new CheckBox{Content="隐藏这部作品的详情背景",IsChecked=previous.Hidden};
        var dialog=Ui.Dialog(this,"作品背景",new Grid(),600,550);var error=Ui.Text("",12,true);
        var choose=Ui.Button("选择本地背景图片",()=>{var path=Ui.PickFile(dialog,"图片|*.jpg;*.jpeg;*.png;*.webp;*.bmp");if(path is null)return;try{if(new FileInfo(path).Length>20*1024*1024)throw new ArgumentException("图片不能超过 20 MB。");selected=JavWriter.ToJpeg(File.ReadAllBytes(path));preview.Source=Ui.Bitmap(path);hide.IsChecked=false;error.Text="";}catch(Exception e)when(e is IOException or ArgumentException){error.Text="图片无法读取，请选择有效图片。";}});
        var save=Ui.Button("保存背景",()=>{try{if(selected is not null)draft=Appearances.Import(key,selected);Appearances.Save(key,draft with{Strength=strength.Value,Hidden=hide.IsChecked==true});ApplyDetailBackdrop();dialog.Close();}catch(IOException){error.Text="保存失败，请检查目录权限。";}});
        var reset=Ui.Button("恢复来源背景",()=>{draft=new();selected=null;strength.Value=.42;hide.IsChecked=false;preview.Source=defaultBackdrop;});
        var layout=new DockPanel();var footer=Ui.Wrap(save,Ui.Button("取消",dialog.Close));DockPanel.SetDock(footer,Dock.Bottom);layout.Children.Add(footer);layout.Children.Add(Ui.Scroll(Ui.Col(Ui.Text("只应用于这部作品",23),Ui.Text("选择宽幅图片效果更好。也可在「图片」页直接选一张作为背景。",13,true),preview,Ui.Wrap(choose,reset),Ui.Text("背景强度",13),strength,hide,error)));dialog.Content=new Border{Padding=new Thickness(24),Child=layout};strength.ValueChanged+=(_,_)=>preview.Opacity=strength.Value;dialog.ShowDialog();
    }
}


