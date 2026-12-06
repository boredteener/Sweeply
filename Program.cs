using System.IO;
using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Data;
using System.Windows.Threading;
using System.Collections.ObjectModel;

namespace Sweeply;
public static class Program {
    [STAThread] public static int Main(string[] args){
        if(args.Contains("--self-test"))return SelfTest.Run();
        if(args.Contains("--scheduled")){
            try{using var mutex=new Mutex(false,@"Local\SweeplyScheduled");if(!mutex.WaitOne(0))return 0;try{
                var rows=Engine.CleanScan(Engine.SystemDrive,true,CancellationToken.None,_=>{});
                Engine.Remove(rows,"Permanent",CancellationToken.None,_=>{},true);return 0;
            }finally{mutex.ReleaseMutex();}}catch{return 1;}
        }
        var app=new Application();app.Run(new MainWindow(args));return 0;
    }
}
public sealed class MainWindow:Window {
    readonly Grid shell=new();readonly StackPanel nav=new();readonly DockPanel page=new();
    readonly TextBlock headline=new(),description=new(),status=new(),summary=new();
    readonly WrapPanel toolbar=new(){Orientation=Orientation.Horizontal};
    readonly WrapPanel footer=new(){Orientation=Orientation.Horizontal};
    readonly ComboBox drives=new(){MinWidth=105,Margin=new Thickness(4)};
    readonly DataGrid table=new();readonly ProgressBar progress=new(){Height=4,Visibility=Visibility.Collapsed};
    readonly ObservableCollection<Result> results=new();readonly List<Button> buttons=new();
    readonly List<Installed> installed=new();CancellationTokenSource? running;
    string current="Overview",target="",analyzeRoot="";bool ready=false;DateTime lastUpdate;
    Brush B(string hex)=>(Brush)new BrushConverter().ConvertFromString(hex)!;
    Brush Bg=>B(Engine.Pref.Dark?"#171C19":"#F7F8F5");
    Brush Panel=>B(Engine.Pref.Dark?"#232C27":"#FFFFFF");
    Brush Ink=>B(Engine.Pref.Dark?"#EAF0EA":"#23362A");
    Brush Muted=>B(Engine.Pref.Dark?"#AABDB0":"#63766A");
    Brush Accent=>B(Engine.Pref.Dark?"#8CB9A0":"#39785B");
    string Drive=>drives.SelectedItem as string??Engine.SystemDrive;
    public MainWindow(string[] args){
        Title="Sweeply · 1.1";Width=1170;Height=780;MinWidth=850;MinHeight=570;WindowStartupLocation=WindowStartupLocation.CenterScreen;
        FontFamily=new FontFamily("Segoe UI");FontSize=14;AllowDrop=true;
        DragOver+=(_,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
        Drop+=async(_,e)=>{if(running!=null)return;if(e.Data.GetData(DataFormats.FileDrop) is string[] p&&p.Length==1){target=p[0];Show("Smart Removal");await Scan();}};
        Closing+=(_,e)=>{if(running!=null){e.Cancel=true;running.Cancel();status.Text="Cancelling… close again once complete.";}};Build();
        Loaded+=async(_,_)=>{try{var previous=Engine.Snapshots().LastOrDefault();Engine.Record();if(previous!=null&&previous.Free.TryGetValue(Engine.SystemDrive,out var old)&&Engine.Free().TryGetValue(Engine.SystemDrive,out var now)&&old-now>=Engine.Pref.MonitorThresholdGB*1024L*1024*1024)status.Text="Storage alert: system drive free space decreased by "+Engine.Format(old-now)+" since last snapshot.";}catch{}
            if(args.Length>=2&&args[0]=="--smart"){target=args[1];Show("Smart Removal");await Scan();}
        };
    }
    Button Btn(string text,Action action,bool primary=false){
        var b=new Button{Content=text,Padding=new Thickness(13,8,13,8),Margin=new Thickness(3),Foreground=primary?(Engine.Pref.Dark?B("#15291D"):Brushes.White):Ink,Background=primary?Accent:Panel,BorderBrush=B(Engine.Pref.Dark?"#3C5142":"#D9E3D9"),BorderThickness=new Thickness(1),Cursor=System.Windows.Input.Cursors.Hand};
        var template=new ControlTemplate(typeof(Button));var border=new FrameworkElementFactory(typeof(Border));border.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));border.SetBinding(Border.BackgroundProperty,new Binding("Background"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});border.SetBinding(Border.BorderBrushProperty,new Binding("BorderBrush"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});border.SetBinding(Border.BorderThicknessProperty,new Binding("BorderThickness"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});
        var cp=new FrameworkElementFactory(typeof(ContentPresenter));cp.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);cp.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);cp.SetBinding(FrameworkElement.MarginProperty,new Binding("Padding"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});border.AppendChild(cp);template.VisualTree=border;b.Template=template;
        b.Click+=(_,_)=>{try{action();}catch(Exception ex){MessageBox.Show(ex.Message,"Sweeply",MessageBoxButton.OK,MessageBoxImage.Warning);}};return b;
    }
    void Build(){
        Background=Bg;Foreground=Ink;Content=shell;shell.Children.Clear();shell.ColumnDefinitions.Clear();shell.ColumnDefinitions.Add(new(){Width=new GridLength(206)});shell.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
        nav.Children.Clear();nav.Background=B(Engine.Pref.Dark?"#202A23":"#E6EEE6");nav.Margin=new Thickness(0);
        var brand=new TextBlock{Text="Sweeply",FontSize=30,FontWeight=FontWeights.SemiBold,Foreground=Accent,Margin=new Thickness(20,22,0,0)};nav.Children.Add(brand);
        nav.Children.Add(new TextBlock{Text="VERSION 1.1  ·  FREE",FontSize=10,Foreground=Muted,Margin=new Thickness(21,0,0,19)});
        foreach(var name in new[]{"Overview","Quick Clean","Deep Clean","Extreme Clean","Disk Analyzer","AppData Explorer","Smart Removal","Uninstaller","Leftovers","Large Files","Duplicates","Empty Folders","Storage Migration","History","Settings"}){
            var b=Btn(name,()=>{if(running==null)Show(name);});b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Margin=new Thickness(12,2,12,2);nav.Children.Add(b);
        }
        var scrollNav=new ScrollViewer{Content=nav,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};shell.Children.Add(scrollNav);Grid.SetColumn(page,1);shell.Children.Add(page);page.Children.Clear();page.Margin=new Thickness(24,20,24,20);
        var top=new StackPanel();headline.FontSize=29;headline.FontWeight=FontWeights.SemiBold;headline.Foreground=Ink;description.Foreground=Muted;description.TextWrapping=TextWrapping.Wrap;description.Margin=new Thickness(0,5,0,12);
        top.Children.Add(headline);top.Children.Add(description);top.Children.Add(toolbar);top.Children.Add(progress);DockPanel.SetDock(top,Dock.Top);page.Children.Add(top);
        var bottom=new StackPanel();summary.Foreground=Accent;summary.FontWeight=FontWeights.SemiBold;summary.TextWrapping=TextWrapping.Wrap;status.Foreground=Muted;status.TextWrapping=TextWrapping.Wrap;status.Margin=new Thickness(0,5,0,5);bottom.Children.Add(summary);bottom.Children.Add(status);bottom.Children.Add(footer);DockPanel.SetDock(bottom,Dock.Bottom);page.Children.Add(bottom);
        table.AutoGenerateColumns=false;table.CanUserAddRows=false;table.CanUserDeleteRows=false;table.SelectionMode=DataGridSelectionMode.Extended;table.EnableRowVirtualization=true;table.EnableColumnVirtualization=true;table.HeadersVisibility=DataGridHeadersVisibility.Column;table.GridLinesVisibility=DataGridGridLinesVisibility.Horizontal;table.Background=Panel;table.Foreground=Ink;table.RowBackground=Panel;table.AlternatingRowBackground=Bg;table.BorderBrush=B(Engine.Pref.Dark?"#36453B":"#DFE6DE");
        var rowStyle=new Style(typeof(DataGridRow));rowStyle.Setters.Add(new Setter(Control.ForegroundProperty,Ink));table.RowStyle=rowStyle;
        var headerStyle=new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));headerStyle.Setters.Add(new Setter(Control.BackgroundProperty,Bg));headerStyle.Setters.Add(new Setter(Control.ForegroundProperty,Ink));headerStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8)));table.ColumnHeaderStyle=headerStyle;
        table.Columns.Clear();table.Columns.Add(new DataGridCheckBoxColumn{Header="Pick",Binding=new Binding("Selected"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},Width=48});
        foreach(var (h,prop,w) in new[]{("Type","Category",155d),("Size","Size",95d),("Location","Path",300d),("Review","Risk",180d),("Evidence / notes","Evidence",270d)})
            table.Columns.Add(new DataGridTextColumn{Header=h,Binding=new Binding(prop),Width=new DataGridLength(w),IsReadOnly=true});
        table.ItemsSource=results;table.CellEditEnding+=OnEdit;page.Children.Add(table);
        drives.ItemsSource=Engine.Free().Keys.ToList();drives.SelectedItem=Engine.SystemDrive;ready=true;Show(current);
    }
    void OnEdit(object? sender,DataGridCellEditEndingEventArgs e)=>Dispatcher.BeginInvoke(new Action(Summarize),DispatcherPriority.Background);
    void Tool(string text,Action a,bool primary=false){var b=Btn(text,a,primary);toolbar.Children.Add(b);buttons.Add(b);}
    void Foot(string text,Action a,bool primary=false){var b=Btn(text,a,primary);footer.Children.Add(b);buttons.Add(b);}
    void Put(IEnumerable<Result> rows){results.Clear();foreach(var x in rows)results.Add(x);Summarize();}
    Result Info(string type,string path,string note,long bytes=0)=>new(){Category=type,Path=path,Evidence=note,Bytes=bytes,Risk="Information only"};
    void Show(string name){
        if(!ready||running!=null)return;current=name;headline.Text=name;toolbar.Children.Clear();footer.Children.Clear();buttons.Clear();results.Clear();status.Text="Ready.";summary.Text="";
        description.Text=name switch{
            "Overview"=>"See real drive capacity and choose what to investigate. No files are changed by scanning.",
            "Quick Clean"=>"Scan recognized temporary files and shader caches older than seven days.",
            "Deep Clean"=>"Find known app, browser, gaming, Adobe and development caches. Close affected apps before cleaning.",
            "Extreme Clean"=>"Known caches plus advanced Windows storage tools. System changes require separate approval.",
            "Disk Analyzer"=>"Read-only folder breakdown; expand by selecting a folder and opening it.",
            "AppData Explorer"=>"Explore hidden per-user application data without deleting anything automatically.",
            "Smart Removal"=>"Drop a file or application folder here, or choose it below. Related paths are candidates, not proof of ownership.",
            "Uninstaller"=>"Use the registered application uninstaller first. Sweeply does not silently remove installed programs.",
            "Leftovers"=>"Review old folders without an exact installed-app match. These can belong to active apps.",
            "Large Files"=>"Find individual files at least 100 MiB; nothing selected automatically.",
            "Duplicates"=>"Match content with SHA-256. Keep at least one verified copy. Recycle or quarantine only.",
            "Empty Folders"=>"Read-only scan for truly empty, accessible, unprotected directories. Review in Explorer.",
            "Storage Migration"=>"Relocate only through supported app settings. No automatic moving of installed programs or system folders.",
            "History"=>"View actual free-space changes and operation logs. Recycle and same-drive quarantine do not immediately free disk space.",
            "Settings"=>"Configure exclusions, dark mode, Explorer integration, quarantine and optional scheduled quick cleaning.",_=>""};
        switch(name){
            case "Overview":
                foreach(var d in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady))results.Add(Info("Drive",d.Name,$"{Engine.Format(d.AvailableFreeSpace)} free of {Engine.Format(d.TotalSize)}",d.TotalSize-d.AvailableFreeSpace));
                Tool("Refresh",()=>Show("Overview"));Tool("Deep clean C:",()=>{drives.SelectedItem=Engine.SystemDrive;Show("Deep Clean");_=Scan();},true);Tool("Explore storage",()=>{Show("Disk Analyzer");_=Scan();});break;
            case "Settings":Settings();break;
            case "History":History();break;
            case "Storage Migration":Migration();break;
            case "Uninstaller":Apps();break;
            default:
                if(name=="Smart Removal"){
                    Tool("Choose folder",()=>Choose(true));Tool("Choose file",()=>Choose(false));Tool("Find related files",()=>_=Scan(),true);
                    if(target!="")status.Text=target;
                }else if(name=="Leftovers"||name=="AppData Explorer"){Tool("Scan",()=>_=Scan(),true);}
                else{toolbar.Children.Add(drives);Tool("Scan drive",()=>{analyzeRoot="";_=Scan();},true);}
                Tool("Cancel",()=>running?.Cancel());
                if(name=="Empty Folders"){Foot("Open in Explorer",OpenSelected);}
                else if(name=="Disk Analyzer"||name=="AppData Explorer"){Foot("Explore selected folder",()=>{if(table.SelectedItem is Result x&&Directory.Exists(x.Path)){analyzeRoot=x.Path;_=Scan();}});Foot("Open in Explorer",OpenSelected);Foot("Inspect with Smart Removal",SmartSelected);}
                else if(name=="Leftovers"){Foot("Inspect with Smart Removal",SmartSelected);Foot("Open in Explorer",OpenSelected);}
                else{
                    Foot("Select eligible",()=>{foreach(var x in results)x.Selected=x.Actionable&&x.Risk=="Regenerable";table.Items.Refresh();Summarize();});
                    Foot("Clear selection",()=>{foreach(var x in results)x.Selected=false;table.Items.Refresh();Summarize();});
                    Foot("Recycle",()=>_=Remove("Recycle"),true);Foot("Quarantine",()=>_=Remove("Quarantine"));if(name.EndsWith("Clean"))Foot("Delete caches",()=>_=Remove("Permanent"));
                    if(name=="Extreme Clean"){Tool("Windows tools",WindowsTools);Tool("Find large files",()=>{Show("Large Files");_=Scan();});}
                }break;
        }
        Summarize();
    }
    void Choose(bool folder){
        if(folder){var dlg=new OpenFolderDialog{Title="Choose a specific application folder"};if(dlg.ShowDialog()==true)target=dlg.FolderName;else return;}
        else{var dlg=new OpenFileDialog{Title="Choose a file or executable",CheckFileExists=true};if(dlg.ShowDialog()==true)target=dlg.FileName;else return;}
        status.Text=target;_=Scan();
    }
    void OpenSelected(){if(table.SelectedItem is Result x){var p=Directory.Exists(x.Path)?x.Path:Path.GetDirectoryName(x.Path);if(p!=null&&Directory.Exists(p))Process.Start(new ProcessStartInfo("explorer.exe"){ArgumentList={p},UseShellExecute=false});}}
    void SmartSelected(){if(table.SelectedItem is Result x&&(File.Exists(x.Path)||Directory.Exists(x.Path))){target=x.Path;Show("Smart Removal");_=Scan();}}
    void Summarize(){
        var picked=results.Where(x=>x.Selected&&x.Actionable).ToList();var bytes=picked.Sum(x=>x.Allocated);
        summary.Text=$"{results.Count:N0} results · {picked.Count:N0} eligible selected · {Engine.Format(bytes)} selected file storage (estimate)";
        if(picked.Count>0){summary.Text+=" · "+string.Join(" / ",picked.GroupBy(x=>Path.GetPathRoot(x.Path)).Select(g=>g.Key+" "+Engine.Format(g.Sum(x=>x.Allocated))));}
    }
    void Busy(bool active){
        progress.Visibility=active?Visibility.Visible:Visibility.Collapsed;progress.IsIndeterminate=active;drives.IsEnabled=!active;table.IsEnabled=!active;nav.IsEnabled=!active;
        foreach(var b in buttons)b.IsEnabled=!active||Convert.ToString(b.Content)=="Cancel";
    }
    void ReportProgress(string s){if((DateTime.UtcNow-lastUpdate).TotalMilliseconds<110)return;lastUpdate=DateTime.UtcNow;Dispatcher.BeginInvoke(new Action(()=>status.Text=s));}
    async Task Scan(){
        if(running!=null)return;table.CommitEdit();var mode=current;var drive=Drive;var chosen=target;var root=analyzeRoot;running=new CancellationTokenSource();var ct=running.Token;Busy(true);results.Clear();status.Text="Scanning…";
        try{
            var rows=await Task.Run(()=>mode switch{
                "Quick Clean"=>Engine.CleanScan(drive,true,ct,ReportProgress),
                "Deep Clean" or "Extreme Clean"=>Engine.CleanScan(drive,false,ct,ReportProgress),
                "Disk Analyzer"=>Engine.Analyze(root==""?drive:root,ct,ReportProgress),
                "AppData Explorer"=>Engine.Analyze(root==""?Path.Combine(Engine.Home,"AppData"):root,ct,ReportProgress),
                "Large Files"=>Engine.Analyze(drive,ct,ReportProgress,true),
                "Duplicates"=>Engine.Duplicates(drive,ct,ReportProgress),
                "Empty Folders"=>Engine.EmptyFolders(drive,ct,ReportProgress),
                "Smart Removal"=>Engine.Smart(chosen,ct,ReportProgress),
                "Leftovers"=>Engine.Leftovers(ct,ReportProgress),_=>new List<Result>()});
            Put(rows);status.Text="Scan complete. Review selected paths. Inaccessible locations and links may be omitted.";
        }catch(OperationCanceledException){status.Text="Scan cancelled. No files changed.";}catch(Exception e){status.Text=e.Message;}finally{running.Dispose();running=null;Busy(false);}
    }
    async Task Remove(string method){
        if(running!=null)return;table.CommitEdit(DataGridEditingUnit.Cell,true);table.CommitEdit(DataGridEditingUnit.Row,true);
        var rows=results.ToList();var count=rows.Count(x=>x.Selected&&x.Actionable);
        if(count==0){status.Text="Select eligible files first.";return;}
        if(MessageBox.Show($"{method} {count:N0} selected files?\n\n"+(method=="Permanent"?"Known cache files are permanently deleted.":"Files remain recoverable where Windows or quarantine permits. This may not free space." )+"\nClose related applications before proceeding.","Confirm removal",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
        running=new CancellationTokenSource();var ct=running.Token;Busy(true);
        try{var report=await Task.Run(()=>Engine.Remove(rows,method,ct,ReportProgress));Put(rows.Where(x=>!x.Selected||File.Exists(x.Path)));status.Text=$"{report.Done:N0} processed; {report.Skipped:N0} skipped. Actual change: "+string.Join("; ",report.FreeAfter.Select(x=>x.Key+" "+Engine.Format(x.Value-report.FreeBefore.GetValueOrDefault(x.Key,x.Value))));}
        catch(Exception e){status.Text="Operation stopped: "+e.Message+" Check History and original paths before retrying.";}finally{running.Dispose();running=null;Busy(false);}
    }
    void Apps(){
        installed.Clear();installed.AddRange(Engine.Apps());
        Put(installed.Select(a=>Info("Installed app",a.Location,a.Name+" · "+a.Publisher+" · "+a.Hive)));
        Foot("Run official uninstaller",()=>{
            if(table.SelectedItem is not Result r)return;var index=results.IndexOf(r);if(index<0)return;var a=installed[index];
            if(string.IsNullOrWhiteSpace(a.Uninstall)){status.Text="No registered command. Use Windows Apps settings.";return;}
            if(MessageBox.Show("Launch registered uninstaller for "+a.Name+"?\n\n"+a.Uninstall,"Uninstall",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            var command=Environment.ExpandEnvironmentVariables(a.Uninstall.Trim());string exe,arguments;
            if(command.StartsWith('"')){int end=command.IndexOf('"',1);if(end<0)throw new InvalidOperationException("Invalid registered command.");exe=command[1..end];arguments=command[(end+1)..].Trim();}
            else {int end=command.IndexOf(".exe",StringComparison.OrdinalIgnoreCase);if(end<0)throw new InvalidOperationException("Unsupported registered command; use Windows Apps settings.");exe=command[..(end+4)];arguments=command[(end+4)..].Trim();}
            if(exe.Equals("msiexec.exe",StringComparison.OrdinalIgnoreCase)){exe=Path.Combine(Environment.SystemDirectory,"msiexec.exe");arguments=System.Text.RegularExpressions.Regex.Replace(arguments,@"(?i)(^|\s)/i(?=\s|\{)","$1/x");}
            if(!Path.IsPathFullyQualified(exe)||!File.Exists(exe)||!exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Registered executable path cannot be verified. Use Windows Apps settings.");
            Process.Start(new ProcessStartInfo(exe,arguments){UseShellExecute=true});status.Text="Uninstaller launched. After it finishes, use Leftovers or Smart Removal.";
        },true);Foot("Inspect install folder",SmartSelected);Foot("Windows Apps",()=>Process.Start(new ProcessStartInfo("ms-settings:appsfeatures"){UseShellExecute=true}));
    }
    void WindowsTools(){
        var menu=new ContextMenu();
        void Add(string label,Action a){var i=new MenuItem{Header=label};i.Click+=(_,_)=>{try{a();}catch(Exception e){status.Text=e.Message;}};menu.Items.Add(i);}
        Add("Windows Storage settings / old installations",()=>Process.Start(new ProcessStartInfo("ms-settings:storagepolicies"){UseShellExecute=true}));
        Add("Analyze component store (DISM)",()=>_=SystemTool("Dism.exe","/Online /Cleanup-Image /AnalyzeComponentStore",false));
        Add("Clean superseded components (DISM)",()=>_=SystemTool("Dism.exe","/Online /Cleanup-Image /StartComponentCleanup",true));
        Add("Open Recycle Bin to review / empty",()=>Process.Start(new ProcessStartInfo("explorer.exe"){ArgumentList={"shell:RecycleBinFolder"},UseShellExecute=false}));
        Add("Disk Cleanup (Windows utility)",()=>Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cleanmgr.exe")){UseShellExecute=true}));
        Add("System Protection / restore point settings",()=>Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"SystemPropertiesProtection.exe")){UseShellExecute=true}));
        Add("Turn off hibernation (also disables Fast Startup)",()=>_=SystemTool("powercfg.exe","/hibernate off",true));
        Add("Restore hibernation",()=>_=SystemTool("powercfg.exe","/hibernate on",true));
        menu.IsOpen=true;
    }
    async Task SystemTool(string exe,string args,bool changes){
        if(running!=null)return;if(MessageBox.Show($"{exe} {args}\n\n"+(changes?"This changes Windows settings or components. Review before approving administrator access.":"Read-only Windows component analysis."),"Windows servicing",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
        var before=Engine.Free();running=new CancellationTokenSource();Busy(true);
        try{using var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,exe),args){UseShellExecute=true,Verb="runas"});if(p==null)throw new IOException("Could not start Windows tool.");status.Text="Windows tool running in a separate window. Do not interrupt servicing.";await p.WaitForExitAsync();var after=Engine.Free();var r=new Report(DateTime.Now,exe+" "+args,before,after,p.ExitCode==0?1:0,p.ExitCode==0?0:1,new(){ "Exit code: "+p.ExitCode});Engine.Log(r);Engine.Record();status.Text="Windows tool exit code "+p.ExitCode+"; actual free-space change: "+Engine.Format(after.GetValueOrDefault(Engine.SystemDrive)-before.GetValueOrDefault(Engine.SystemDrive));}catch(Exception e){status.Text=e.Message;}finally{running.Dispose();running=null;Busy(false);}
    }
    void History(){
        var rows=new List<Result>();foreach(var r in Engine.History()){rows.Add(Info(r.Action,r.At.ToString("g"),$"{r.Done} done / {r.Skipped} skipped · "+string.Join("; ",r.FreeAfter.Select(x=>x.Key+" "+Engine.Format(x.Value-r.FreeBefore.GetValueOrDefault(x.Key,x.Value))))));foreach(var n in r.Notes)rows.Add(Info("Operation detail","",n));}
        foreach(var s in Engine.Snapshots().TakeLast(60).Reverse())rows.Add(Info("Storage snapshot",s.At.ToString("g"),string.Join("; ",s.Free.Select(x=>x.Key+" "+Engine.Format(x.Value)+" free"))));
        Put(rows);Tool("Refresh",()=>Show("History"));Tool("Record snapshot",()=>{Engine.Record();Show("History");});Foot("Open logs",()=>{Directory.CreateDirectory(Engine.State);Process.Start(new ProcessStartInfo("explorer.exe"){ArgumentList={Engine.State},UseShellExecute=false});});
        Foot("Restore quarantine file",Restore);
    }
    void Restore(){
        if(table.SelectedItem is not Result r||!r.Evidence.StartsWith("Quarantine: ")) {status.Text="Select a quarantine operation detail in History.";return;}
        var parts=r.Evidence["Quarantine: ".Length..].Split(" <- ",2,StringSplitOptions.None);if(parts.Length!=2)throw new IOException("Invalid history entry.");
        if(!WithinQuarantine(parts[0])||!Engine.SafeChain(parts[0])||File.Exists(parts[1])||Directory.Exists(parts[1])||Engine.IsProtected(parts[1],false)||!Engine.SafeChain(Path.GetDirectoryName(parts[1])!))throw new IOException("Restore path is unsafe, missing, protected, or already occupied.");
        if(MessageBox.Show("Restore to "+parts[1]+"?","Restore",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        File.Move(parts[0],parts[1]);status.Text="Restored "+parts[1];
    }
    bool WithinQuarantine(string p)=>Engine.Within(p,Engine.Pref.Quarantine);
    void Migration(){
        Put(new[]{Info("After Effects","Edit > Preferences > Media & Disk Cache","Change Disk Cache folder to a dedicated folder on D:. Purge old cache using Adobe's own controls."),Info("Premiere Pro","Edit > Preferences > Media Cache","Change media cache location; remove old cache inside Premiere."),Info("Photoshop","Edit > Preferences > Scratch Disks","Choose D: as a scratch disk and restart Photoshop."),Info("Steam","Settings > Storage","Use Steam's storage manager to move installed games."),Info("Windows","Settings > System > Storage > Advanced storage settings","Change where new content is saved. Move only supported applications using Apps settings.")});
        Foot("Open Windows storage",()=>Process.Start(new ProcessStartInfo("ms-settings:storage"){UseShellExecute=true}));
        Foot("Open D: (if available)",()=>{if(Directory.Exists(@"D:\"))Process.Start(new ProcessStartInfo("explorer.exe"){ArgumentList={@"D:\"},UseShellExecute=false});});
        Tool("Inspect caches",()=>{Show("Deep Clean");_=Scan();},true);
    }
    void Settings(){
        Put(new[]{Info("Exclusions","",string.Join("; ",Engine.Pref.Exclusions)),Info("Quarantine",Engine.Pref.Quarantine,"Must be on same drive as removed files; restore from History."),Info("Appearance",Engine.Pref.Dark?"Dark":"Light","Theme"),Info("Storage alert","",Engine.Pref.MonitorThresholdGB+" GiB loss between snapshots"),Info("Permissions","",new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)?"Administrator":"Standard user"),Info("Explorer menu","","Optional per-user classic context menu (Windows 11: Show more options)."),Info("Scheduled clean","","Optional daily quick clean at 19:00 when signed in; known aged caches only.")});
        Tool("Add exclusion",()=>{var d=new OpenFolderDialog();if(d.ShowDialog()==true){Engine.Pref.Exclusions.Add(d.FolderName);Engine.Save();Show("Settings");}});
        Tool("Clear exclusions",()=>{if(MessageBox.Show("Clear all custom exclusions?","Settings",MessageBoxButton.YesNo)==MessageBoxResult.Yes){Engine.Pref.Exclusions.Clear();Engine.Save();Show("Settings");}});
        Tool("Quarantine folder",()=>{var d=new OpenFolderDialog();if(d.ShowDialog()==true){var p=d.FolderName;if(!Engine.SafeChain(p)||Engine.IsProtected(p)||Directory.EnumerateFileSystemEntries(p).Any()||Engine.Full(p)==Engine.Full(Engine.Home))throw new IOException("Choose a new, empty, unprotected folder.");Engine.Pref.Quarantine=p;Engine.Save();Show("Settings");}});
        Tool("Toggle theme",()=>{Engine.Pref.Dark=!Engine.Pref.Dark;Engine.Save();Process.Start(new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=true});Close();});
        Foot("Install Explorer menu",()=>ExplorerMenu(true));Foot("Remove menu",()=>ExplorerMenu(false));Foot("Schedule",()=>Schedule(true));Foot("Unschedule",()=>Schedule(false));
        Foot("Run as admin",()=>{if(MessageBox.Show("Restart Sweeply with administrator permissions?","Sweeply",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;Process.Start(new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=true,Verb="runas"});Close();});
    }
    void ExplorerMenu(bool add){
        var exe=Environment.ProcessPath??throw new IOException("Cannot identify executable.");
        foreach(var kind in new[]{"*","Directory"}){
            var key=@"Software\Classes\"+kind+@"\shell\SweeplySmartRemoval";
            if(add){using var k=Registry.CurrentUser.CreateSubKey(key);k.SetValue("","Find associated files with Sweeply");k.SetValue("Icon",exe);using var c=k.CreateSubKey("command");c.SetValue("", "\""+exe+"\" --smart \"%1\"");}
            else Registry.CurrentUser.DeleteSubKeyTree(key,false);
        }status.Text=add?"Explorer menu registered for this user. Keep the executable at its current location.":"Explorer menu removed.";
    }
    void Schedule(bool add){
        if(add&&MessageBox.Show("Enable daily permanent deletion of recognized quick-clean caches older than seven days at 19:00 while signed in? No other files are eligible.","Schedule quick clean",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"schtasks.exe")){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        var args=add?new[]{"/Create","/TN","Sweeply Quick Clean","/TR","\""+Environment.ProcessPath+"\" --scheduled","/SC","DAILY","/ST","19:00","/IT","/F"}:new[]{"/Delete","/TN","Sweeply Quick Clean","/F"};
        foreach(var a in args)info.ArgumentList.Add(a);
        using var p=Process.Start(info)!;var output=p.StandardOutput.ReadToEnd();var err=p.StandardError.ReadToEnd();p.WaitForExit();status.Text=p.ExitCode==0?output:err;
    }
}
