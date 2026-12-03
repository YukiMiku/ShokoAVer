using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ShokoAver.Jav;

namespace ShokoAver.Desktop;

internal sealed class PosterCropEditor : Grid
{
    internal PosterCrop Selection { get; }
    internal Slider ZoomSlider { get; } = new(){Minimum=1,Maximum=8,Value=1,SmallChange=.1,LargeChange=.5,TickFrequency=.5};
    internal Image Preview { get; } = new(){Width=174,Height=238,Stretch=Stretch.Fill};
    private readonly BitmapSource bitmap;
    private readonly byte[] original;
    private readonly Canvas canvas = new(){Background=Brushes.Transparent,Focusable=true,ClipToBounds=true,Cursor=Cursors.SizeAll};
    private readonly Image photo;

    private readonly System.Windows.Shapes.Path mask=new(){Fill=new SolidColorBrush(Color.FromArgb(150,0,0,0)),IsHitTestVisible=false};
    private readonly Rectangle outline=new(){Stroke=Brushes.White,StrokeThickness=2,IsHitTestVisible=false};
    private readonly Thumb handle=new(){Width=16,Height=16,Cursor=Cursors.SizeNWSE,Background=Brushes.DodgerBlue};
    private readonly TextBlock dimensions=Ui.Text("",12,true);
    private Point? anchor;
    private double startX,startY,scale=1,offsetX,offsetY;
    internal PosterCropEditor(byte[] bytes)
    {
        // Validate dimensions and decode formats such as WebP before allocating the WPF image.
        original=JavWriter.ToJpeg(bytes);using var stream=new MemoryStream(original);var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=stream;image.EndInit();image.Freeze();bitmap=image;
        Selection=new PosterCrop(bitmap.PixelWidth,bitmap.PixelHeight);
        ColumnDefinitions.Add(new ColumnDefinition());ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(220)});
        photo=new Image{Source=bitmap,Stretch=Stretch.Fill,IsHitTestVisible=false};canvas.Children.Add(photo);canvas.Children.Add(mask);canvas.Children.Add(outline);canvas.Children.Add(handle);Children.Add(canvas);
        var aside=Ui.Col(Ui.Text("封面预览",20),Preview,dimensions,Ui.Text("选区大小",13,true),ZoomSlider,Ui.Wrap(Ui.Button("靠左",()=>Align(0)),Ui.Button("居中",()=>Align(.5)),Ui.Button("靠右",()=>Align(1))),Ui.Button("重置选区",()=>{ZoomSlider.Value=1;Selection.Align(.5);Update();}),Ui.Text("拖动选区移动，拖动右下角或滑块调整大小。\n方向键可微调，Shift 加速。",12,true));aside.Margin=new Thickness(20,0,0,0);Grid.SetColumn(aside,1);Children.Add(aside);
        canvas.SizeChanged+=(_,_)=>Update();ZoomSlider.ValueChanged+=(_,_)=>{Selection.SetZoom(ZoomSlider.Value);Update();};
        canvas.MouseLeftButtonDown+=(_,e)=>{if(e.OriginalSource is Thumb)return;canvas.Focus();var point=e.GetPosition(canvas);if(point.X<offsetX||point.X>offsetX+bitmap.PixelWidth*scale||point.Y<offsetY||point.Y>offsetY+bitmap.PixelHeight*scale)return;var x=(point.X-offsetX)/scale;var y=(point.Y-offsetY)/scale;if(x<Selection.X||x>Selection.X+Selection.Width||y<Selection.Y||y>Selection.Y+Selection.Height)Selection.MoveTo(x-Selection.Width/2,y-Selection.Height/2);anchor=point;startX=Selection.X;startY=Selection.Y;canvas.CaptureMouse();Update();e.Handled=true;};
        canvas.MouseMove+=(_,e)=>{if(anchor is not {} point||e.LeftButton!=MouseButtonState.Pressed)return;var current=e.GetPosition(canvas);Selection.MoveTo(startX+(current.X-point.X)/scale,startY+(current.Y-point.Y)/scale);Update();};
        canvas.MouseLeftButtonUp+=(_,e)=>{anchor=null;canvas.ReleaseMouseCapture();e.Handled=true;};canvas.LostMouseCapture+=(_,_)=>anchor=null;
        handle.DragDelta+=(_,e)=>{var x=Selection.X;var y=Selection.Y;var width=Selection.Width+e.HorizontalChange/scale;var height=Selection.Height+e.VerticalChange/scale;var desired=Math.Abs(e.HorizontalChange)>Math.Abs(e.VerticalChange)*PosterCrop.PosterAspect?width:height*PosterCrop.PosterAspect;ZoomSlider.Value=Selection.Zoom*Selection.Width/Math.Max(1,desired);Selection.MoveTo(x,y);Update();};
        canvas.KeyDown+=(_,e)=>{var step=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?20:1;var dx=e.Key==Key.Left?-step:e.Key==Key.Right?step:0;var dy=e.Key==Key.Up?-step:e.Key==Key.Down?step:0;if(dx!=0||dy!=0){Selection.MoveTo(Selection.X+dx,Selection.Y+dy);Update();e.Handled=true;}};
    }
    internal void Align(double value){Selection.Align(value);Update();}
    internal byte[] Encode()=>Selection.Encode(original);
    private void Update()
    {
        if(canvas.ActualWidth<=0||canvas.ActualHeight<=0)return;
        scale=Math.Min(canvas.ActualWidth/bitmap.PixelWidth,canvas.ActualHeight/bitmap.PixelHeight);offsetX=(canvas.ActualWidth-bitmap.PixelWidth*scale)/2;offsetY=(canvas.ActualHeight-bitmap.PixelHeight*scale)/2;
        photo.Width=bitmap.PixelWidth*scale;photo.Height=bitmap.PixelHeight*scale;Canvas.SetLeft(photo,offsetX);Canvas.SetTop(photo,offsetY);
        var box=new Rect(offsetX+Selection.X*scale,offsetY+Selection.Y*scale,Selection.Width*scale,Selection.Height*scale);
        outline.Width=box.Width;outline.Height=box.Height;Canvas.SetLeft(outline,box.X);Canvas.SetTop(outline,box.Y);Canvas.SetLeft(handle,box.Right-8);Canvas.SetTop(handle,box.Bottom-8);
        mask.Data=new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(new Rect(offsetX,offsetY,photo.Width,photo.Height)),new RectangleGeometry(box));
        var p=Selection.Pixels();Preview.Source=new CroppedBitmap(bitmap,new Int32Rect(p.X,p.Y,p.Width,p.Height));dimensions.Text=$"选区：{p.Width} × {p.Height} 像素";
    }
    internal static byte[]? Choose(Window owner,byte[] bytes)
    {
        var editor=new PosterCropEditor(bytes);byte[]? result=null;var layout=new DockPanel();var dialog=Ui.Dialog(owner,"选择封面区域",layout,1100,760);
        var header=Ui.Text("选择要保留的区域；右侧预览与媒体库封面比例一致。",14,true);DockPanel.SetDock(header,Dock.Top);layout.Children.Add(header);
        var save=Ui.Button("使用此选区",()=>{result=editor.Encode();dialog.DialogResult=true;});var cancel=Ui.Button("取消",dialog.Close);cancel.IsCancel=true;var buttons=Ui.Wrap(save,cancel);DockPanel.SetDock(buttons,Dock.Bottom);layout.Children.Add(buttons);layout.Children.Add(editor);dialog.ShowDialog();return result;
    }
}

