using SkiaSharp;

namespace ShokoAver.Jav;

// Coordinates always refer to the original image, independent of display size or DPI.
public sealed class PosterCrop
{
    public const double PosterAspect = 174d / 238;
    public int ImageWidth { get; }
    public int ImageHeight { get; }
    public double X { get; private set; }
    public double Y { get; private set; }
    public double Width { get; private set; }
    public double Height { get; private set; }
    public double Zoom { get; private set; } = 1;
    private readonly double fitWidth, fitHeight;
    public PosterCrop(int width,int height)
    {
        if(width<=0||height<=0)throw new ArgumentOutOfRangeException(nameof(width));
        ImageWidth=width;ImageHeight=height;fitWidth=Math.Min(width,height*PosterAspect);fitHeight=fitWidth/PosterAspect;
        Width=fitWidth;Height=fitHeight;X=(width-Width)/2;Y=(height-Height)/2;
    }
    public void SetZoom(double zoom)
    {
        if(!double.IsFinite(zoom))throw new ArgumentOutOfRangeException(nameof(zoom));
        var centerX=X+Width/2;var centerY=Y+Height/2;Zoom=Math.Clamp(zoom,1,8);Width=fitWidth/Zoom;Height=fitHeight/Zoom;MoveTo(centerX-Width/2,centerY-Height/2);
    }
    public void MoveTo(double x,double y)
    {
        if(!double.IsFinite(x)||!double.IsFinite(y))throw new ArgumentOutOfRangeException(nameof(x));
        X=Math.Clamp(x,0,ImageWidth-Width);Y=Math.Clamp(y,0,ImageHeight-Height);
    }
    public void Align(double horizontal){MoveTo((ImageWidth-Width)*Math.Clamp(horizontal,0,1),(ImageHeight-Height)/2);}
    public (int X,int Y,int Width,int Height) Pixels()
    {
        var width=Math.Max(1,(int)Math.Round(Width));var height=Math.Max(1,(int)Math.Round(Height));
        return (Math.Clamp((int)Math.Round(X),0,ImageWidth-width),Math.Clamp((int)Math.Round(Y),0,ImageHeight-height),width,height);
    }
    public byte[] Encode(byte[] original)
    {
        if(original.Length>20*1024*1024)throw new ArgumentException("图片不能超过 20 MB。");
        using var codec=SKCodec.Create(new SKMemoryStream(original))??throw new InvalidDataException("无法识别图片。");
        if((long)codec.Info.Width*codec.Info.Height>40_000_000||codec.Info.Width!=ImageWidth||codec.Info.Height!=ImageHeight)throw new InvalidDataException("图片尺寸不匹配。");
        using var bitmap=SKBitmap.Decode(codec)??throw new InvalidDataException("无法解码图片。");var rect=Pixels();
        using var crop=new SKBitmap();if(!bitmap.ExtractSubset(crop,new SKRectI(rect.X,rect.Y,rect.X+rect.Width,rect.Y+rect.Height)))throw new InvalidDataException("无法裁剪选区。");
        using var image=SKImage.FromBitmap(crop);using var encoded=image.Encode(SKEncodedImageFormat.Jpeg,95);return encoded.ToArray();
    }
}
