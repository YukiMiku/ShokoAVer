using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ShokoAver.Core;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private TextBox kodiRoots=null!; private ComboBox kodiMode=null!; private Button kodiPreview=null!; private DataGrid kodiTable=null!;
    private UIElement BuildKodi()
    {
        Expander? configExpander=null;var roots=Ui.Input("",650);roots.AcceptsReturn=true;roots.Height=62;roots.Width=double.NaN;roots.HorizontalAlignment=HorizontalAlignment.Stretch;roots.VerticalContentAlignment=VerticalAlignment.Top;roots.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;roots.HorizontalScrollBarVisibility=ScrollBarVisibility.Auto;roots.TextWrapping=TextWrapping.NoWrap;
        var season=Ui.Input("1",75);var mode=Ui.Choice("NFO / 图片导出","文件整理改名");
        var overwrite=new CheckBox{Content="覆盖 NFO（先备份）"};var art=new CheckBox{Content="导出海报与剧照",IsChecked=true};var fix=new CheckBox{Content="改名时修正 NFO 季号"};
        var table=new DataGrid{IsReadOnly=false,SelectionMode=DataGridSelectionMode.Extended};
        table.Columns.Add(new DataGridComboBoxColumn{Header="状态",ItemsSource=new[]{"CREATE","SKIP","UNCHANGED","ERROR","RENAME","CONFLICT"},SelectedItemBinding=new Binding("Status"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},Width=115});
        void Column(string title,string field,int width,bool readOnly=false)=>table.Columns.Add(new DataGridTextColumn{Header=title,Binding=new Binding(field){Mode=readOnly?BindingMode.OneWay:BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},Width=width,IsReadOnly=readOnly});
        Column("影片","FileName",210,true);Column("作品标题","Title",180);Column("季","Season",55);Column("集","Episode",55);Column("分集标题","EpisodeTitle",180);Column("目标文件","Target",310);Column("说明","Note",220);
        kodiRoots=roots;kodiMode=mode;kodiTable=table;var drafts=new List<KodiDraft>();var planMode=-1;var planReady=false;var generationInputs="";Button? executeButton=null;var result=Ui.Text("生成计划后，双击单元格即可修改。SKIP 可改为 CREATE，并补齐标题和集号。",12,true);
        var plot=Ui.Input("",700);plot.AcceptsReturn=true;plot.Height=85;plot.TextWrapping=TextWrapping.Wrap;plot.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        table.SelectionChanged+=(_,_)=>{plot.SetBinding(TextBox.TextProperty,new Binding("Description"){Source=table.SelectedItem,Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});};
        string[] Directories()=>KodiRootPaths();
        string GenerationInputs()=>mode.SelectedIndex+"|"+season.Text.Trim()+"|"+string.Join("|",Directories().OrderBy(p=>p,StringComparer.OrdinalIgnoreCase));
        void UpdatePlanSummary()
        {
            if(!planReady)return;
            result.Text=(planMode==0?"当前计划：NFO / 图片导出":"当前计划：文件整理改名")+" · 直接编辑下表后点击执行；目录、模式与季号的更改仅用于下次生成。\n"+string.Join(" · ",drafts.GroupBy(x=>x.Status).Select(g=>g.Key+" "+g.Count()));
        }
        table.CurrentCellChanged+=(_,_)=>UpdatePlanSummary();
        table.CellEditEnding+=(_,_)=>Dispatcher.InvokeAsync(UpdatePlanSummary);
        List<KodiRow> EditedPlan(){if(!table.CommitEdit(DataGridEditingUnit.Cell,true)||!table.CommitEdit(DataGridEditingUnit.Row,true))throw new ArgumentException("请先修正表格中的无效输入。");return drafts.Select(x=>x.Build(planMode==1)).ToList();}
        var preview=Ui.Button("生成计划",()=>Run("生成 Kodi 计划",async ct=>{
            if(drafts.Count>0&&!Ui.Confirm(this,"重新生成会替换当前表格及手动修正。继续？"))return;
            if(!int.TryParse(season.Text,out var s)||s<0||s>999)throw new ArgumentException("季号应为 0–999。");
            if(Directories().Length==0||Directories().Any(x=>!Directory.Exists(x)))throw new ArgumentException("请选择存在的根目录。");
            var directories=Directories();var requestedInputs=GenerationInputs();var requestedMode=mode.SelectedIndex;var requestedOverwrite=overwrite.IsChecked==true;var rows=requestedMode==0?await new KodiService(shoko).PlanExportAsync(directories,s,requestedOverwrite,Reporter(),ct):await new KodiService(shoko).PlanRenameAsync(directories,s,Reporter(),ct);
            drafts=rows.Select(r=>KodiDraft.From(r,s)).ToList();table.ItemsSource=drafts;planMode=requestedMode;planReady=true;generationInputs=requestedInputs;executeButton!.Content=planMode==0?"执行计划 · 写入 NFO / 图片":"执行计划 · 整理改名";executeButton.IsEnabled=drafts.Count>0;if(configExpander is not null)configExpander.IsExpanded=false;UpdatePlanSummary();
        }));
        var apply=Ui.Button("执行计划",()=>Run("执行 Kodi 计划",async ct=>{
            if(!planReady||planMode<0)throw new ArgumentException("请先生成计划。");
            var executionMode=planMode;var allowOverwrite=overwrite.IsChecked==true;var exportArt=art.IsChecked==true;var fixNfo=fix.IsChecked==true;
            var plan=EditedPlan();UpdatePlanSummary();var count=plan.Count(x=>x.Status is "CREATE" or "RENAME"||executionMode==0&&exportArt&&x.Status=="UNCHANGED");
            if(count==0){status.Text="没有可执行项。NFO 导出请将需要写入的行设为 CREATE，改名请设为 RENAME；SKIP 行不会执行。";return;}
            var modeLabel=executionMode==0?"NFO / 图片导出":"文件整理改名";
            var settingsNote=executionMode==0?$"覆盖已有文件：{(allowOverwrite?"是（先备份）":"否（保留原文件）")}；导出图片：{(exportArt?"是":"否")}":$"同步修正 NFO 季号：{(fixNfo?"是":"否")}";
            var keep=executionMode==0&&!allowOverwrite?plan.Count(x=>x.Status=="CREATE"&&File.Exists(x.Target)):0;
            var keepNote=keep>0?$"\n其中 {keep} 个分集 NFO 已存在，将保留原文件；需要更新时请取消并勾选覆盖。":"";
            var changedNote=generationInputs!=GenerationInputs()?"\n注意：上方目录、模式或季号已更改，本次仍执行当前表格中的原计划；若要换处理范围，请取消并重新生成。":"";
            if(!Ui.Confirm(this,$"执行当前表格中的 {count} 项：{modeLabel}。\n{settingsNote}{keepNote}{changedNote}\n以表格的文件路径、标题、季号、集号和状态为准。SKIP 行不会执行。","确认执行计划"))return;
            if(executionMode==1&&!Ui.Confirm(this,"再次确认：修改影片及同名字幕、NFO 的文件名；已有目标不会被覆盖。","确认改名"))return;
            string outcome;
            if(executionMode==0){var written=await new KodiService(shoko,ShokoAver.Jav.JavWriter.ToJpeg,AnimePosterOverride).ApplyExportAsync(plan,allowOverwrite,exportArt,Reporter(),ct);outcome=$"执行结束：新建 NFO {written.CreatedNfo} · 更新 NFO {written.UpdatedNfo} · 保留已有 NFO {written.KeptNfo} · 写入图片 {written.WrittenImages}。";}
            else {await Task.Run(()=>KodiService.ApplyRename(plan,fixNfo,ct),ct);outcome=$"已执行 {count} 项改名。";}
            executeButton!.IsEnabled=false;planReady=false;
            var report=Path.Combine(data.Root,"reports","kodi-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv");
            KodiService.Report(report,plan);status.Text=outcome+" CSV 报告已保存。";result.Text=status.Text;
        }));
        executeButton=apply;apply.IsEnabled=false;apply.SetResourceReference(Control.BackgroundProperty,"Accent");apply.SetResourceReference(Control.ForegroundProperty,"OnAccent");
        kodiPreview=preview;var bulk=Ui.Choice("SKIP","CREATE","RENAME","UNCHANGED");
        var configGrid=new Grid();configGrid.ColumnDefinitions.Add(new ColumnDefinition());configGrid.ColumnDefinitions.Add(new ColumnDefinition());
        var rootCount=Ui.Text("已选择 0 个目录 · 编辑目录可查看完整清单",12,true);roots.TextChanged+=(_,_)=>rootCount.Text=$"已选择 {KodiRootPaths().Length} 个目录 · 编辑目录可查看完整清单";
        var paths=Ui.Col(Ui.Wrap(Ui.Text("本机根目录（每行一个）",15),rootCount),roots,Ui.Wrap(Ui.Button("添加目录",()=>{var dir=Ui.PickFolder(this);if(dir is not null)roots.Text+=(roots.Text.Length>0?Environment.NewLine:"")+dir;}),Ui.Button("从 Shoko 读取",()=>Run("读取目录",ReadKodiRootsAsync)),Ui.Button("编辑目录",()=>BuildKodiRootEditor().Show())));
        var options=Ui.Col(Ui.Wrap(mode,Ui.Text("季号"),season),overwrite,art,fix);options.Margin=new Thickness(20,0,0,0);Grid.SetColumn(options,1);configGrid.Children.Add(paths);configGrid.Children.Add(options);var config=Ui.Card(configGrid);
        configExpander=new Expander{Header="01  配置目录与处理方式",Content=new ScrollViewer{Content=config,MaxHeight=190,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},IsExpanded=true,Margin=new Thickness(0,0,0,14)};var page=new DockPanel();var header=Ui.Col(Ui.PageHeader("Kodi 工作区","生成计划后可编辑每项状态与资料，再确认执行。","EXPORT / ORGANIZE"),configExpander,Ui.Wrap(preview,apply,bulk,Ui.Button("修改选中行状态",()=>{table.CommitEdit();foreach(var row in table.SelectedItems.Cast<KodiDraft>())row.Status=bulk.SelectedItem.ToString()!;table.Items.Refresh();UpdatePlanSummary();}),Ui.Button("导出计划 CSV",()=>{var file=Ui.SaveFile(this,"Kodi-计划.csv","CSV 报告|*.csv");if(file is not null)Run("导出计划",_=>{KodiService.Report(file,EditedPlan());return Task.CompletedTask;});})));
        header.Children.Add(result);DockPanel.SetDock(header,Dock.Top);page.Children.Add(header);
        var details=new Expander{Header="编辑所选行的简介",Content=plot,Margin=new Thickness(0,8,0,0)};DockPanel.SetDock(details,Dock.Bottom);page.Children.Add(details);page.Children.Add(table);return page;
    }
}



