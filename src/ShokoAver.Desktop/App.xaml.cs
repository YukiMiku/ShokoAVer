using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using ShokoAver.Core;

namespace ShokoAver.Desktop;
public partial class App : Application
{
    private Mutex? mutex;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);EventManager.RegisterClassHandler(typeof(Window),FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,_)=>{if(sender is Window window){window.Icon=Ui.Bitmap(Path.Combine(AppContext.BaseDirectory,"assets","shokoaver-mark.png"));NativeTheme.Apply(window);}}));
        var root = Environment.GetEnvironmentVariable("SHOKOAVER_DATA") ?? Path.Combine(AppContext.BaseDirectory, "data");
        mutex = new Mutex(true, "Local\\ShokoAver-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(root).ToUpperInvariant())))[..20], out var first);
        if (!first) { if (!e.Args.Any(a=>a.StartsWith("--verify",StringComparison.Ordinal))) MessageBox.Show("这个数据目录的 ShokoAver 已在运行。", "ShokoAver"); Shutdown(2); return; }
        if(e.Args.Length==2&&e.Args[0]=="--verify-poster-crop"){ShutdownMode=ShutdownMode.OnExplicitShutdown;Dispatcher.InvokeAsync(()=>Shutdown(PosterCropVerification.Run(Path.GetFullPath(e.Args[1]))));return;}
        var data = new LocalData(root); Bootstrap.ProtectDirectory(root);
        if (!data.Settings.ProxyInitialized) { data.Settings.ProxyInitialized = true; data.Save(); }
        if(e.Args.Length==2&&e.Args[0]=="--verify-clean-start"){ShutdownMode=ShutdownMode.OnExplicitShutdown;Dispatcher.InvokeAsync(async()=>{var hidden=new MainWindow(data,false);Shutdown(await hidden.VerifyCleanStartAsync(Path.GetFullPath(e.Args[1])));});return;}
        if(e.Args.Length==2&&e.Args[0]=="--verify-visual-refresh"){data.Settings.JavPartition=true;ShutdownMode=ShutdownMode.OnExplicitShutdown;Dispatcher.InvokeAsync(async()=>{var hidden=new MainWindow(data,false);Shutdown(await hidden.VerifyVisualRefreshAsync(Path.GetFullPath(e.Args[1])));});return;}
        if(e.Args.Length==2&&e.Args[0]=="--verify-jav-artwork")
        {
            ShutdownMode=ShutdownMode.OnExplicitShutdown;Dispatcher.InvokeAsync(async()=>{var hidden=new MainWindow(data,false);Shutdown(await hidden.VerifyJavArtworkAsync(Path.GetFullPath(e.Args[1])));});return;
        }
        if(e.Args.Length==2&&e.Args[0]=="--verify-jav-workflow")
        {
            ShutdownMode=ShutdownMode.OnExplicitShutdown;Dispatcher.InvokeAsync(async()=>{var hidden=new MainWindow(data,false);Shutdown(await hidden.VerifyJavWorkflowAsync(Path.GetFullPath(e.Args[1])));});return;
        }
        if (e.Args.Length == 2 && e.Args[0] == "--verify-real-library")
        {
            ShutdownMode=ShutdownMode.OnExplicitShutdown;Dispatcher.InvokeAsync(async()=>{var hidden=new MainWindow(data,false);Shutdown(await hidden.VerifyRealLibraryAsync(Path.GetFullPath(e.Args[1])));});return;
        }
        if (e.Args.Length == 2 && e.Args[0] == "--verify")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Dispatcher.InvokeAsync(async () => { var code = 1; try { var hidden = new MainWindow(data, false); code = await hidden.VerifyInBackgroundAsync(Path.GetFullPath(e.Args[1])); } catch (Exception ex) { Directory.CreateDirectory(e.Args[1]); File.WriteAllText(Path.Combine(e.Args[1], "error.txt"), ex.GetType().Name); } Shutdown(code); }); return;
        }
        DispatcherUnhandledException += (_, args) => { data.Log("界面操作失败：" + args.Exception.GetType().Name); MessageBox.Show("操作未完成，请查看应用日志中的错误类型。", "ShokoAver"); args.Handled = true; };
        var window = new MainWindow(data); MainWindow = window; window.Show();
    }
    protected override void OnExit(ExitEventArgs e) { mutex?.Dispose(); base.OnExit(e); }
}




