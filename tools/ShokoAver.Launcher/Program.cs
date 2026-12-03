// The small C# bootstrapper uses the .NET Framework bundled with supported
// Windows 10/11, so it can install .NET 8 before the WPF application starts.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class Program
{
    const string Metadata = "https://builds.dotnet.microsoft.com/dotnet/release-metadata/8.0/releases.json";
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16000000 };
    static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string RuntimeHome = Environment.GetEnvironmentVariable("SHOKOAVER_RUNTIME_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShokoAver", "Runtime", "8-x64");
    static readonly string RuntimeStamp = Path.Combine(RuntimeHome, "verified-runtime-v1.txt");
    static readonly string[] Frameworks = { "Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App", "Microsoft.AspNetCore.App" };

    [STAThread]
    static int Main(string[] args)
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        var test = args.Length == 2 && (args[0] == "--check-runtime" || args[0] == "--prepare-runtime");
        try
        {
            if (!Environment.Is64BitOperatingSystem) throw new InvalidOperationException("此版本需要 64 位 Windows 10/11。");
            var runtime = test ? FindRuntime() : CachedRuntime() ?? FindRuntime();
            if (test)
            {
                if (runtime == null && args[0] == "--prepare-runtime") runtime = PrepareAsync(delegate { }, CancellationToken.None).GetAwaiter().GetResult();
                File.WriteAllText(args[1], Json.Serialize(new { Ready = runtime != null, Runtime = runtime, Architecture = "x64", RequiredFrameworks = Frameworks }), Encoding.UTF8);
                return runtime == null ? 1 : 0;
            }
            if (runtime != null) { RememberRuntime(runtime); Launch(runtime, args); return 0; }
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            using (var window = new SetupWindow())
            {
                window.Shown += async delegate
                {
                    try { var installed = await PrepareAsync(window.Report, window.Cancellation.Token); window.Cancellation.Token.ThrowIfCancellationRequested(); window.Hide(); RememberRuntime(installed); Launch(installed, args); window.Complete = true; window.Close(); }
                    catch (OperationCanceledException)
                    {
                        if (window.Cancellation.IsCancellationRequested) { window.Complete = true; window.Close(); }
                        else window.ShowDownloadHelp("下载超时。可以使用下方微软官方入口手动安装所需运行库，再点击重新检测。");
                    }
                    catch (Exception e) { window.ShowDownloadHelp("准备未完成：" + SafeError(e)); }
                };
                Application.Run(window);
            }
            return 0;
        }
        catch (Exception e)
        {
            if (test) File.WriteAllText(args[1], Json.Serialize(new { Ready = false, Error = SafeError(e) }), Encoding.UTF8);
            else MessageBox.Show(SafeError(e), "ShokoAver 启动", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 1;
        }
    }

    static string SafeError(Exception e)
    {
        if (e is OperationCanceledException) return "下载已取消或超时。";
        if (e is HttpRequestException || e is WebException) return "无法连接微软官方下载服务，请检查网络或系统代理。";
        if (e is UnauthorizedAccessException) return "运行环境目录不可写，请检查 Windows 账户权限。";
        if (e is InvalidOperationException || e is InvalidDataException) return e.Message;
        return "无法完成启动（" + e.GetType().Name + "）。请检查安装目录、磁盘空间后重试。";
    }

    static bool HasRuntime(string root)
    {
        if (String.IsNullOrWhiteSpace(root) || !IsX64Dotnet(root)) return false;
        return Frameworks.All(framework =>
        {
            var shared = Path.Combine(root, "shared", framework);
            return Directory.Exists(shared) && Directory.GetDirectories(shared).Any(d => { Version v; return Version.TryParse(Path.GetFileName(d), out v) && v.Major == 8 && v.Minor == 0 && v.Build >= 34 && File.Exists(Path.Combine(d, framework + ".deps.json")); });
        });
    }
    static bool IsX64Dotnet(string root)
    {
        try
        {
            using (var input = new BinaryReader(File.OpenRead(Path.Combine(root, "dotnet.exe"))))
            {
                input.BaseStream.Position = 0x3c; var header = input.ReadInt32();
                if (header < 64 || header > input.BaseStream.Length - 6) return false;
                input.BaseStream.Position = header; return input.ReadUInt32() == 0x4550 && input.ReadUInt16() == 0x8664;
            }
        }
        catch (Exception e) { if (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) return false; throw; }
    }
    static string FindRuntime()
    {
        var roots = new List<string> { RuntimeHome, Environment.GetEnvironmentVariable("DOTNET_ROOT_X64"), Environment.GetEnvironmentVariable("DOTNET_ROOT"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet") };
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
            using (var installed = machine.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64"))
                if (installed != null) roots.Add(installed.GetValue("InstallLocation") as string);
        foreach (var root in roots.Where(r => !String.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!HasRuntime(root)) continue;
            try
            {
                var info = new ProcessStartInfo(Path.Combine(root, "dotnet.exe"), "--list-runtimes") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var p = Process.Start(info)) { var output = p.StandardOutput.ReadToEnd(); if (p.WaitForExit(5000) && p.ExitCode == 0 && Frameworks.All(f => output.Contains(f + " 8.0."))) return root; }
            }
            catch (System.ComponentModel.Win32Exception) { }
        }
        return null;
    }

    static bool Official(Uri uri) { return uri.Scheme == "https" && String.IsNullOrEmpty(uri.UserInfo) && new[] { "builds.dotnet.microsoft.com", "download.visualstudio.microsoft.com", "dotnetcli.azureedge.net", "dotnetcli.blob.core.windows.net" }.Contains(uri.Host.ToLowerInvariant()); }
    static async Task<HttpResponseMessage> GetAsync(HttpClient client, Uri url, CancellationToken ct)
    {
        for (var i = 0; i < 5; i++)
        {
            if (!Official(url)) throw new InvalidDataException("下载地址未通过微软来源校验。");
            var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400) { var location = response.Headers.Location; response.Dispose(); if (location == null) break; url = location.IsAbsoluteUri ? location : new Uri(url, location); continue; }
            response.EnsureSuccessStatusCode(); return response;
        }
        throw new InvalidDataException("运行环境下载重定向无效。");
    }
    static HttpClientHandler CreateDownloadHandler()
    {
        var proxy = WebRequest.GetSystemWebProxy(); proxy.Credentials = CredentialCache.DefaultCredentials;
        return new HttpClientHandler { AllowAutoRedirect = false, UseProxy = true, Proxy = proxy };
    }
    static async Task<string> PrepareAsync(Action<string> report, CancellationToken ct, TimeSpan? deadline = null)
    {
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
        // HttpClient's timeout does not cover streaming the response body.
        timeout.CancelAfter(deadline ?? TimeSpan.FromMinutes(10)); ct = timeout.Token;
        // A named semaphore permits async continuations on another thread.
        using (var gate = new Semaphore(1, 1, "Local\\ShokoAver-Runtime-8-x64"))
        {
            report("正在检查 .NET 8 运行环境…");
            while (!gate.WaitOne(0)) { report("另一个 ShokoAver 正在准备运行环境，请稍候…"); await Task.Delay(500, ct); }
            string stage = null;
            try
            {
                var existing = FindRuntime(); if (existing != null) return existing;
                Directory.CreateDirectory(Path.GetDirectoryName(RuntimeHome)); stage = RuntimeHome + ".install-" + Guid.NewGuid().ToString("N"); Directory.CreateDirectory(stage);
                // Follow Windows system proxy / PAC settings. No per-app or
                // environment-variable proxy configuration is stored or shipped.
                var handler = CreateDownloadHandler();
                using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(15) })
                {
                    Dictionary<string, object> metadata;
                    using (var response = await GetAsync(client, new Uri(Metadata), ct)) metadata = Json.Deserialize<Dictionary<string, object>>(await response.Content.ReadAsStringAsync());
                    var latest = (string)metadata["latest-runtime"];
                    var release = ((System.Collections.IEnumerable)metadata["releases"]).Cast<Dictionary<string, object>>().First(r => (string)((Dictionary<string, object>)r["runtime"])["version"] == latest);
                    foreach (var component in new[] { "aspnetcore-runtime", "windowsdesktop", "runtime" })
                    {
                        if (component == "runtime" && Directory.Exists(Path.Combine(stage, "shared", "Microsoft.NETCore.App"))) continue;
                        var item = (Dictionary<string, object>)release[component];
                        var archive = ((System.Collections.IEnumerable)item["files"]).Cast<Dictionary<string, object>>().First(f => (string)f["rid"] == "win-x64" && ((string)f["url"]).EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
                        var file = Path.Combine(stage, component + ".download"); var url = new Uri((string)archive["url"]);
                        using (var response = await GetAsync(client, url, ct))
                        using (var input = await response.Content.ReadAsStreamAsync())
                        using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                        {
                            var buffer = new byte[81920]; long total = 0; int read; var timer = Stopwatch.StartNew();
                            while ((read = await input.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
                            {
                                total += read; if (total > 300L * 1024 * 1024) throw new InvalidDataException("运行环境压缩包超过预期大小。");
                                await output.WriteAsync(buffer, 0, read, ct);
                                if (timer.ElapsedMilliseconds > 200) { report("首次启动：正在下载微软 .NET " + latest + "\r\n" + component + " · " + (total / 1048576.0).ToString("F1") + " MB\r\n仅首次需要下载，完成后自动启动。"); timer.Restart(); }
                            }
                        }
                        report("正在校验并安装 " + component + "…");
                        using (var hash = SHA512.Create()) using (var input = File.OpenRead(file))
                            if (BitConverter.ToString(hash.ComputeHash(input)).Replace("-", "").ToLowerInvariant() != ((string)archive["hash"]).ToLowerInvariant()) throw new InvalidDataException("运行环境校验失败，未执行下载文件；请重试。");
                        await Task.Run(() => Extract(file, stage, ct), ct); File.Delete(file);
                    }
                }
                if (!HasRuntime(stage)) throw new InvalidDataException("运行环境不完整，未替换现有环境。");
                ct.ThrowIfCancellationRequested();
                if (Directory.Exists(RuntimeHome)) Directory.Move(RuntimeHome, RuntimeHome + ".previous-" + DateTime.Now.ToString("yyyyMMddHHmmssfff"));
                Directory.Move(stage, RuntimeHome); stage = null;
                var ready = FindRuntime(); if (ready == null) throw new InvalidOperationException("运行环境无法启动，请检查 Windows 系统更新。"); return ready;
            }
            finally { if (stage != null && Directory.Exists(stage)) try { Directory.Delete(stage, true); } catch (IOException) { } gate.Release(); }
        }
        }
    }
    static void Extract(string archive, string destination, CancellationToken ct)
    {
        var prefix = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        using (var zip = ZipFile.OpenRead(archive))
        {
            long total = 0;
            foreach (var entry in zip.Entries)
            {
                ct.ThrowIfCancellationRequested(); total += entry.Length; if (total > 1500L * 1024 * 1024) throw new InvalidDataException("解压大小超过限制。");
                var target = Path.GetFullPath(Path.Combine(destination, entry.FullName));
                if (!target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("运行环境压缩包路径无效。");
                if (entry.Name.Length == 0) { Directory.CreateDirectory(target); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(target)); entry.ExtractToFile(target, true);
            }
        }
    }
    static string CachedRuntime()
    {
        try{if(!File.Exists(RuntimeStamp))return null;var lines=File.ReadAllLines(RuntimeStamp);if(lines.Length<2||!Path.IsPathRooted(lines[0]))return null;return lines.Skip(1).All(File.Exists)&&lines.Length==5&&lines.Skip(2).All(file=>{Version v;return Version.TryParse(Path.GetFileName(Path.GetDirectoryName(file)),out v)&&v.Major==8&&v.Minor==0&&v.Build>=34;})?lines[0]:null;}catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
    }
    static void RememberRuntime(string runtime)
    {
        if(CachedRuntime()==runtime)return;
        try{var files=new List<string>{runtime,Path.Combine(runtime,"dotnet.exe")};foreach(var f in Frameworks){var dir=Directory.GetDirectories(Path.Combine(runtime,"shared",f)).Where(d=>{Version version;return Version.TryParse(Path.GetFileName(d),out version)&&version.Major==8&&version.Minor==0&&version.Build>=34;}).OrderByDescending(d=>Version.Parse(Path.GetFileName(d))).First();files.Add(Path.Combine(dir,f+".deps.json"));}Directory.CreateDirectory(Path.GetDirectoryName(RuntimeStamp));File.WriteAllLines(RuntimeStamp,files,Encoding.UTF8);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static void Launch(string runtime, string[] args)
    {
        var assembly = Path.Combine(Home, "ShokoAver.dll"); if (!File.Exists(assembly)) throw new InvalidOperationException("程序文件不完整，请完整解压安装包后启动。");
        var start = new ProcessStartInfo(Path.Combine(runtime,"dotnet.exe"), Quote(assembly)+" "+String.Join(" ", args.Select(Quote))) { UseShellExecute = false, WorkingDirectory = Home, CreateNoWindow = true };
        start.EnvironmentVariables["DOTNET_ROOT"] = runtime; start.EnvironmentVariables["DOTNET_ROOT_X64"] = runtime;
        Process.Start(start);
    }
    static string Quote(string value)
    {
        var b = new StringBuilder("\""); var slashes = 0;
        foreach (var c in value) { if (c == '\\') { slashes++; continue; } if (c == '"') { b.Append('\\', slashes * 2 + 1); b.Append('"'); } else { b.Append('\\', slashes); b.Append(c); } slashes = 0; }
        b.Append('\\', slashes * 2); b.Append('"'); return b.ToString();
    }
    sealed class SetupWindow : Form
    {
        readonly Label status; readonly Button cancel; readonly Button retry; readonly LinkLabel desktopLink, serverLink; public readonly CancellationTokenSource Cancellation = new CancellationTokenSource(); public bool Complete;
        public SetupWindow()
        {
            Text = "ShokoAver · 准备运行环境"; Width = 560; Height = 265; StartPosition = FormStartPosition.CenterScreen; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
            Font = new Font("Microsoft YaHei UI", 10); BackColor = Color.FromArgb(18, 25, 38); ForeColor = Color.White;
            try { Icon = Icon.ExtractAssociatedIcon(Path.Combine(Home, "ShokoAver.exe")); } catch { }
            status = new Label { Left = 26, Top = 28, Width = 495, Height = 115, Text = "正在检查环境…" }; Controls.Add(status);
            Controls.Add(new ProgressBar { Left = 26, Top = 148, Width = 495, Height = 8, Style = ProgressBarStyle.Marquee });
            cancel = new Button { Left = 411, Top = 177, Width = 110, Height = 32, Text = "取消", BackColor = Color.FromArgb(227,235,246), ForeColor = Color.FromArgb(18,25,38), FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false }; cancel.Click += delegate { Close(); }; Controls.Add(cancel);
            desktopLink = DownloadLink(".NET 8 Desktop Runtime · Windows x64", 178, "https://dotnet.microsoft.com/en-us/download/dotnet/thank-you/runtime-desktop-8.0.34-windows-x64-installer");
            serverLink = DownloadLink("ASP.NET Core 8 Runtime · Windows x64", 213, "https://dotnet.microsoft.com/en-us/download/dotnet/thank-you/runtime-aspnetcore-8.0.34-windows-x64-installer");
            retry = new Button { Left = 280, Top = 260, Width = 120, Height = 32, Text = "重新检测", BackColor = Color.FromArgb(227,235,246), ForeColor = Color.FromArgb(18,25,38), FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, Visible = false };
            retry.Click += delegate
            {
                var runtime = FindRuntime();
                if (runtime == null) { Report("尚未检测到完整的 x64 .NET 8 运行环境。\r\n请安装 Desktop Runtime 和 ASP.NET Core Runtime 两项，再重新检测；无需安装 SDK。"); return; }
                try { Hide(); RememberRuntime(runtime); Launch(runtime, Environment.GetCommandLineArgs().Skip(1).ToArray()); Complete = true; Close(); }
                catch (Exception e) { Show(); Report(SafeError(e)); }
            };
            Controls.Add(retry);
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (!Complete && !Cancellation.IsCancellationRequested) { e.Cancel = true; Cancellation.Cancel(); cancel.Enabled = false; Report("正在取消下载…"); } };
        }
        public void Report(string text) { if (IsDisposed) return; if (InvokeRequired) { BeginInvoke(new Action<string>(Report), text); return; } status.Text = text; }
        LinkLabel DownloadLink(string text, int top, string url)
        {
            var link = new LinkLabel { Left = 26, Top = top, Width = 495, Height = 28, Text = text, LinkColor = Color.LightSkyBlue, Visible = false };
            link.LinkClicked += delegate { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { Report("无法打开浏览器。请访问 dotnet.microsoft.com/download/dotnet/8.0，下载上述两项 Windows x64 运行库。"); } };
            Controls.Add(link); return link;
        }
        public void ShowDownloadHelp(string reason)
        {
            Report(reason + "\r\n需要两项 x64 运行库，无需 SDK。网络连接跟随 Windows 系统代理。");
            Height = 350; desktopLink.Visible = serverLink.Visible = retry.Visible = true; cancel.Top = 260;
            foreach (var bar in Controls.OfType<ProgressBar>()) bar.Visible = false;
            Complete = true; cancel.Text = "关闭"; cancel.Enabled = true;
        }
    }
}
