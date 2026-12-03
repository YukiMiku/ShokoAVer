using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace ShokoAver.Desktop;
internal static class PosterCropVerification
{
    internal static int Run(string output)
    {
        Directory.CreateDirectory(output);using var bitmap=new SKBitmap(900,600);using(var canvas=new SKCanvas(bitmap)){canvas.Clear(SKColors.Orange);using var paint=new SKPaint{Color=SKColors.SteelBlue};canvas.DrawRect(450,0,450,600,paint);}using var img=SKImage.FromBitmap(bitmap);using var data=img.Encode(SKEncodedImageFormat.Png,100);
        var editor=new PosterCropEditor(data.ToArray()){Background=Brushes.White};editor.Measure(new Size(1000,600));editor.Arrange(new Rect(0,0,1000,600));editor.UpdateLayout();editor.Align(1);editor.ZoomSlider.Value=1.5;
        editor.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty,"Background");editor.UpdateLayout();var selected=editor.Selection.Pixels();var preview=(CroppedBitmap)editor.Preview.Source;using var saved=SKBitmap.Decode(editor.Encode());
        var valid=preview.SourceRect.X==selected.X&&preview.PixelWidth==saved.Width&&preview.PixelHeight==saved.Height&&saved.GetPixel(saved.Width/2,saved.Height/2).Blue>100;
        var rendered=new RenderTargetBitmap(1000,600,96,96,PixelFormats.Pbgra32);rendered.Render(editor);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(rendered));using(var file=File.Create(Path.Combine(output,"crop-neutral.png")))png.Save(file);
        File.WriteAllText(Path.Combine(output,"crop-ui.json"),JsonSerializer.Serialize(new{PreviewMatchesSavedCrop=valid,SelectionWidth=selected.Width,SelectionHeight=selected.Height,NoWindowShown=true},new JsonSerializerOptions{WriteIndented=true}));return valid?0:1;
    }
}

