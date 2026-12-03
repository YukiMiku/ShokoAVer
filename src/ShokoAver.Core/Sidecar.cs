using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;

namespace ShokoAver.Core;

public sealed class Sidecar : IAsyncDisposable
{
    private Process? process;
    private string pipe = "";
    private IntPtr job;
    public bool LastStopGraceful { get; private set; } = true;
    public bool Running => process is { HasExited: false };
    public async Task StartAsync(string executable, string dataDirectory, CancellationToken ct)
    {
        if (Running) return; LastStopGraceful=true;
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        if (!File.Exists(Path.Combine(dataDirectory, "shokoaver-managed.marker"))) throw new InvalidOperationException("内置服务数据目录未经初始化。");
        pipe = "ShokoAver-" + Guid.NewGuid().ToString("N");
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(executable)!, RedirectStandardOutput = true, RedirectStandardError = true };
        info.ArgumentList.Add(dataDirectory); info.ArgumentList.Add(Environment.ProcessId.ToString()); info.ArgumentList.Add(pipe);
        process = Process.Start(info) ?? throw new InvalidOperationException("内置 Shoko 启动失败。");
        var log = Path.Combine(dataDirectory, "host-startup.log");
        void ReadLine(object sender, DataReceivedEventArgs e) { var line = e.Data; if (line is null) return; if (line.StartsWith("Unhandled exception.") || line.StartsWith("File name:") || line.StartsWith("Managed Shoko host failed:") || line.StartsWith("You must install") || line.StartsWith("Framework:") || line.StartsWith("Architecture:")) { lock (this) File.AppendAllText(log, line + Environment.NewLine); } }
        process.OutputDataReceived += ReadLine; process.ErrorDataReceived += ReadLine; process.BeginOutputReadLine(); process.BeginErrorReadLine();
        job = CreateJobObject(IntPtr.Zero, null);
        if (job == IntPtr.Zero) { process.Kill(true); throw new InvalidOperationException("无法创建服务生命周期保护。"); }
        var limits = new JobExtendedLimits(); limits.BasicLimitInformation.LimitFlags = 0x2000; var size = Marshal.SizeOf<JobExtendedLimits>(); var memory = Marshal.AllocHGlobal(size);
        try { Marshal.StructureToPtr(limits, memory, false); if (!SetInformationJobObject(job, 9, memory, (uint)size) || !AssignProcessToJobObject(job, process.Handle)) { process.Kill(true); throw new InvalidOperationException("无法关联服务生命周期保护。"); } }
        finally { Marshal.FreeHGlobal(memory); }
        await Task.Delay(500, ct); if (process.HasExited) throw new InvalidOperationException("内置服务启动后退出，请查看日志。");
    }
    public async ValueTask DisposeAsync()
    {
        try
        {
            if (Running)
            {
                using var client = new NamedPipeClientStream(".", pipe, PipeDirection.Out, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3)); await client.ConnectAsync(timeout.Token); using var writer = new StreamWriter(client, Encoding.UTF8, leaveOpen: true) { AutoFlush = true }; await writer.WriteLineAsync("stop");
                using var exitTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(20)); await process!.WaitForExitAsync(exitTimeout.Token);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or TimeoutException) { if (Running) { LastStopGraceful=false; process!.Kill(true); await process.WaitForExitAsync(); } }
        finally { if (job != IntPtr.Zero) { CloseHandle(job); job = IntPtr.Zero; } process?.Dispose(); process = null; }
    }
    [StructLayout(LayoutKind.Sequential)] private struct BasicLimits { public long PerProcessUserTimeLimit, PerJobUserTimeLimit; public uint LimitFlags; public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize; public uint ActiveProcessLimit; public UIntPtr Affinity; public uint PriorityClass, SchedulingClass; }
    [StructLayout(LayoutKind.Sequential)] private struct IoCounters { public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount; }
    [StructLayout(LayoutKind.Sequential)] private struct JobExtendedLimits { public BasicLimits BasicLimitInformation; public IoCounters IoInfo; public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateJobObject(IntPtr attributes, string? name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint length);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
