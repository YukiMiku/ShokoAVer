using System.Diagnostics;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shoko.Server.Server;
using Shoko.Server.Settings;
using Shoko.Server.Utilities;

namespace ShokoAver.Host;

internal static class Program
{
    public static int Main(string[] args)
    {
        AssemblyLoadContext.Default.Resolving += (_, name) =>
        {
            var file = Path.Combine(AppContext.BaseDirectory, name.Name + ".dll"); return File.Exists(file) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(file) : null;
        };
        if (args.Length != 3 || !int.TryParse(args[1], out var parentId)) return 2;
        var data = Path.GetFullPath(args[0]);
        if (!File.Exists(Path.Combine(data, "shokoaver-managed.marker"))) return 2;
        Environment.SetEnvironmentVariable("SHOKO_HOME", data);
        Environment.SetEnvironmentVariable("ASPNETCORE_HOSTINGSTARTUPASSEMBLIES", typeof(Program).Assembly.GetName().Name);
        return RunAsync(args, parentId).GetAwaiter().GetResult();
    }
    private static async Task<int> RunAsync(string[] args, int parentId)
    {
        using var loggerFactory = LoggerFactory.Create(_ => { });
        try
        {
            Utils.SetInstance(); Utils.InitLogger();
            var settings = new SettingsProvider(loggerFactory.CreateLogger<SettingsProvider>()); settings.LoadSettings(); settings.GetSettings().TMDB.DownloadAllOverviews=true; Utils.SettingsProvider = settings;
            var startup = new Startup(loggerFactory.CreateLogger<Startup>(), settings); await startup.Start();
            var lifetime = Utils.ServiceContainer.GetRequiredService<IHostApplicationLifetime>();
            using var stop = new CancellationTokenSource();
            var pipeTask = Task.Run(async () =>
            {
                try
                {
                    using var pipe = new NamedPipeServerStream(args[2], PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await pipe.WaitForConnectionAsync(stop.Token); using var reader = new StreamReader(pipe); if (await reader.ReadLineAsync(stop.Token) == "stop") lifetime.StopApplication();
                }
                catch (OperationCanceledException) { }
                catch (IOException) { }
            });
            var parentTask = Task.Run(async () =>
            {
                try { var parent = Process.GetProcessById(parentId); await parent.WaitForExitAsync(stop.Token); lifetime.StopApplication(); } catch (ArgumentException) { lifetime.StopApplication(); } catch (OperationCanceledException) { }
            });
            await startup.WaitForShutdown(); stop.Cancel(); await Task.WhenAll(pipeTask, parentTask); NLog.LogManager.Shutdown(); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine("Managed Shoko host failed: " + e.GetType().Name); return 1; }
    }
}
