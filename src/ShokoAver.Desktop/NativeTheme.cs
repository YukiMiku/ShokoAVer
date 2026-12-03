using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
namespace ShokoAver.Desktop;
internal static class NativeTheme
{
    [DllImport("dwmapi.dll")]private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    internal static void Apply(Window window)
    {
        var hwnd=new WindowInteropHelper(window).Handle;if(hwnd==IntPtr.Zero)return;
        var brush=Application.Current.TryFindResource("Background") as SolidColorBrush;var color=brush?.Color??Colors.Black;var dark=color.R+color.G+color.B<384?1:0;var caption=color.R|(color.G<<8)|(color.B<<16);var text=dark==1?0xF4F3F0:0x30251B;
        DwmSetWindowAttribute(hwnd,20,ref dark,4);DwmSetWindowAttribute(hwnd,35,ref caption,4);DwmSetWindowAttribute(hwnd,36,ref text,4);
    }
}
