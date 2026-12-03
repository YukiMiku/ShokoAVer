using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace ShokoAver.Core;

public static class Json
{
    public static JsonElement At(this JsonElement e, params string[] path)
    {
        foreach (var part in path) { if (e.ValueKind != JsonValueKind.Object) return default; var p = e.EnumerateObject().FirstOrDefault(p => p.Name.Equals(part, StringComparison.OrdinalIgnoreCase)); e = p.Value; }
        return e;
    }
    public static string Text(this JsonElement e, params string[] path) { var v = e.At(path); return v.ValueKind is JsonValueKind.String ? v.GetString() ?? "" : v.ValueKind is JsonValueKind.Number ? v.ToString() : ""; }
    public static int Int(this JsonElement e, params string[] path) { var v = e.At(path); return v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0; }
    public static JsonElement[] Rows(this JsonElement e) => e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().ToArray() : e.At("List").ValueKind == JsonValueKind.Array ? e.At("List").EnumerateArray().ToArray() : [];
}

public sealed class AppSettings
{
    public string ShokoAddress { get; set; } = "http://127.0.0.1:18117/api/v3.0/";
    public bool UseEmbedded { get; set; } = true;
    public string Credentials { get; set; } = "";
    public string ProxyProtected { get; set; } = "";
    public bool ProxyInitialized { get; set; }
    public bool FirstRunGuideCompleted { get; set; }
    public string[] Sources { get; set; } = ["dmm", "javbus", "jav321"];
    public bool EnableJavDb { get; set; } = false;
    public string[] LibraryRoots { get; set; } = [];
    public Dictionary<int,string> PlaybackRoots { get; set; } = new();
    public string OutputDirectory { get; set; } = "";
    public bool Overwrite { get; set; }
    public bool DarkTheme { get; set; } = true;
    public bool JavPartition { get; set; }
    public string TitleFormat { get; set; } = "[{num}]{title}";
    public string DataRoot { get; set; } = "";
    public bool PreviewData { get; set; } = true;
    public bool DownloadArt { get; set; } = true;
}

public sealed class LocalData
{
    public string Root { get; }
    public AppSettings Settings { get; private set; }
    public event Action<string>? Logged;
    public LocalData(string? root = null)
    {
        Root = Path.GetFullPath(root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShokoAver"));
        Directory.CreateDirectory(Root);
        try { Settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path.Combine(Root, "settings.json"))) ?? new(); } catch { Settings = new(); }
        if (Settings.OutputDirectory.Length == 0) Settings.OutputDirectory = Path.Combine(Root, "exports");
    }
    public void Save() => Files.AtomicText(Path.Combine(Root, "settings.json"), System.Text.Json.JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true }), true);
    public static string Protect(string value)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
    }
    public static string Unprotect(string value)
    {
        if (value.Length == 0) return ""; if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value), null, DataProtectionScope.CurrentUser));
    }
    public void Log(string text)
    {
        // Callers use fixed operation names, counts, and safe codes only.
        var line = $"{DateTime.Now:HH:mm:ss}  {text}";
        Directory.CreateDirectory(Path.Combine(Root, "logs"));
        lock (this) File.AppendAllText(Path.Combine(Root, "logs", $"{DateTime.Today:yyyyMMdd}.log"), line + Environment.NewLine);
        Logged?.Invoke(line);
    }
}

public static class Files
{
    private static readonly ConcurrentDictionary<string, object> Locks = new(StringComparer.OrdinalIgnoreCase);
    public static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase) { ".mkv", ".mp4", ".avi", ".m4v", ".mov", ".wmv", ".ts", ".webm", ".ogm", ".flv", ".rmvb" };
    public static string SafeName(string value)
    {
        var clean = new string(value.Select(c => char.IsControl(c) || Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.', ' ');
        if (clean.Length == 0) clean = "Unknown";
        if (System.Text.RegularExpressions.Regex.IsMatch(clean.Split('.')[0], "^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) clean = "_" + clean;
        return clean[..Math.Min(150, clean.Length)];
    }
    public static bool AtomicBytes(string path, byte[] bytes, bool overwrite)
    {
        path = Path.GetFullPath(path); lock (Locks.GetOrAdd(path, _ => new()))
        {
            if (File.Exists(path) && !overwrite) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllBytes(temp, bytes); File.Move(temp, path, overwrite); return true; } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
    public static bool AtomicText(string path, string text, bool overwrite) => AtomicBytes(path, new UTF8Encoding(false).GetBytes(text), overwrite);
    public static XDocument ReadXml(string path)
    {
        using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4 * 1024 * 1024 }); return XDocument.Load(reader);
    }
    public static IEnumerable<string> Videos(string root, CancellationToken ct)
    {
        var stack = new Stack<string>(); stack.Push(Path.GetFullPath(root));
        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested(); var dir = stack.Pop(); if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) continue;
            string[] files; string[] directories; try { files = Directory.GetFiles(dir); directories = Directory.GetDirectories(dir); } catch (UnauthorizedAccessException) { continue; } catch (IOException) { continue; }
            foreach (var file in files) if (VideoExtensions.Contains(Path.GetExtension(file))) yield return file;
            foreach (var child in directories) stack.Push(child);
        }
    }
}
