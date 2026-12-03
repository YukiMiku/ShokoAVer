using System.IO;
using System.Windows.Controls;
using System.Xml.Linq;
using ShokoAver.Core;
using ShokoAver.Jav;
namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private Button LocalBackgroundButton(LibraryItem item)=>Ui.Button("导入本地背景",()=>{var path=Ui.PickFile(this,"图片|*.jpg;*.jpeg;*.png;*.webp;*.bmp");if(path is not null)Run("导入作品背景",_=>{SaveDetailBackground(item,path);return Task.CompletedTask;});});
    private void ImportAnimePoster(LibraryItem item)
    {
        var path=Ui.PickFile(this,"图片|*.jpg;*.jpeg;*.png;*.webp;*.bmp");if(path is null)return;
        Run("导入作品封面",async ct=>{
            if(new FileInfo(path).Length>20*1024*1024)throw new ArgumentException("图片不能超过 20 MB。");
            var bytes=PosterCropEditor.Choose(this,JavWriter.ToJpeg(await File.ReadAllBytesAsync(path,ct)));if(bytes is null)return;
            await SyncAnimePosterNfoAsync(item,bytes,ct);
            var saved=Appearances.Import(DetailKey(item)+":poster",bytes);item.Image=Ui.Bitmap(saved.Image);InvalidateShokoCatalog();if(activeDetailBody is not null)activeDetailBody.Content=await BuildSeriesImagesAsync(item,ct);status.Text="自定义封面已保存；已有系列 NFO 已同步。没有 NFO 的目录可使用 Kodi 工具导出。";
        });
    }
    private async Task SyncAnimePosterNfoAsync(LibraryItem item,byte[] bytes,CancellationToken ct)
    {
            var files=await shoko.AllAsync($"Series/{item.Id}/File?include=AbsolutePaths",ct);
            var dirs=files.SelectMany(f=>f.At("Locations").Rows()).Select(ResolvePlayback).Where(File.Exists).Select(Path.GetDirectoryName).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);
            // Only synchronize existing series NFOs, preserving unrelated metadata.
            foreach(var dir in dirs){var nfo=Path.Combine(dir,"tvshow.nfo");if(!File.Exists(nfo))continue;var xml=Files.ReadXml(nfo);if(xml.Root?.Name.LocalName!="tvshow")throw new InvalidDataException("已有 tvshow.nfo 格式无效，封面未更新。");var root=xml.Root;var ns=root.Name.Namespace;foreach(var e in root.Elements().Where(e=>e.Name.LocalName=="thumb"&&(string?)e.Attribute("aspect")=="poster").ToArray())e.Remove();root.Add(new XElement(ns+"thumb",new XAttribute("aspect","poster"),"poster.jpg"));var poster=Path.Combine(dir,"poster.jpg");var oldNfo=File.ReadAllBytes(nfo);var oldPoster=File.Exists(poster)?File.ReadAllBytes(poster):null;var suffix="."+Guid.NewGuid().ToString("N")+".bak";Files.AtomicBytes(nfo+suffix,oldNfo,false);if(oldPoster is not null)Files.AtomicBytes(poster+suffix,oldPoster,false);try{Files.AtomicBytes(poster,bytes,true);Files.AtomicText(nfo,xml.ToString(),true);}catch{Files.AtomicBytes(nfo,oldNfo,true);if(oldPoster is not null)Files.AtomicBytes(poster,oldPoster,true);else if(File.Exists(poster))File.Delete(poster);throw;}}
    }
    private string? AnimePosterOverride(int id)=>Appearances.Read("anime:"+data.Settings.ShokoAddress+"|"+data.Settings.DataRoot+"|"+id+":poster").Image;
}
