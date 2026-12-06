using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Microsoft.VisualBasic.FileIO;

namespace Sweeply;
public sealed record Entry(string Path,long Bytes,long Modified,string Identity,uint Links,long Allocated);
public sealed class Result {
    public bool Selected {get;set;}
    public string Category {get;init;}="";
    public string Path {get;init;}="";
    public string Evidence {get;init;}="";
    public string Risk {get;init;}="";
    public long Bytes {get;init;}
    public long Allocated {get;init;}
    public bool Actionable {get;init;}
    public Entry? File {get;init;}
    public string Size => Engine.Format(Bytes);
}
public sealed class Preferences {
    public bool Dark {get;set;}
    public List<string> Exclusions {get;set;}=new();
    public string Quarantine {get;set;}="";
    public long MonitorThresholdGB {get;set;}=5;
}
public sealed record Report(DateTime At,string Action,Dictionary<string,long> FreeBefore,Dictionary<string,long> FreeAfter,int Done,int Skipped,List<string> Notes);
public sealed record Snapshot(DateTime At,Dictionary<string,long> Free);
public sealed record Rule(string Category,string Root,int Days,bool Quick);
public sealed record Installed(string Name,string Publisher,string Location,string Key,string Hive,string Uninstall,string Quiet);
public static class Engine {
    public static readonly string Home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static readonly string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static readonly string Roam=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static readonly string Common=Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    public static readonly string Win=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    public static readonly string State=Path.Combine(Local,"Sweeply");
    public static readonly string SystemDrive=Path.GetPathRoot(Win)??"C:\\";
    static readonly string PrefPath=Path.Combine(State,"settings.json");
    public static Preferences Pref=Load();
    public static string Format(long n) {
        var sign=n<0?"−":""; double d=Math.Abs((double)n); string[] u={"B","KiB","MiB","GiB","TiB"}; int i=0;
        while(d>=1024 && i<u.Length-1){d/=1024;i++;} return sign+d.ToString(i==0?"0":"0.##")+" "+u[i];
    }
    public static string Full(string p)=>Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
    public static bool Within(string p,string root) {
        if(string.IsNullOrWhiteSpace(root))return false;
        try {p=Full(p);root=Full(root);return p.Equals(root,StringComparison.OrdinalIgnoreCase)||p.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase);}catch{return false;}
    }
    static Preferences Load(){try{return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(PrefPath))??new();}catch{return new();}}
    public static void Save(){Directory.CreateDirectory(State);File.WriteAllText(PrefPath,JsonSerializer.Serialize(Pref,new JsonSerializerOptions{WriteIndented=true}));}
    public static Dictionary<string,long> Free()=>DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady).ToDictionary(d=>d.Name,d=>d.AvailableFreeSpace,StringComparer.OrdinalIgnoreCase);
    public static void Log(Report r){Directory.CreateDirectory(State);File.AppendAllText(Path.Combine(State,"history.jsonl"),JsonSerializer.Serialize(r)+Environment.NewLine);}
    public static List<Report> History(){try{return File.ReadLines(Path.Combine(State,"history.jsonl")).Select(s=>JsonSerializer.Deserialize<Report>(s)!).Where(x=>x!=null).Reverse().ToList();}catch{return new();}}
    public static List<Snapshot> Snapshots(){try{return File.ReadLines(Path.Combine(State,"storage.jsonl")).Select(s=>JsonSerializer.Deserialize<Snapshot>(s)!).Where(x=>x!=null).ToList();}catch{return new();}}
    public static void Record(){Directory.CreateDirectory(State);File.AppendAllText(Path.Combine(State,"storage.jsonl"),JsonSerializer.Serialize(new Snapshot(DateTime.Now,Free()))+Environment.NewLine);}
    static IEnumerable<string> ProtectedRoots(){
        yield return Win;yield return State;yield return Path.Combine(SystemDrive,"Windows.old");yield return Path.Combine(SystemDrive,"Recovery");
        yield return Path.Combine(SystemDrive,"System Volume Information");yield return Path.Combine(SystemDrive,"Program Files");yield return Path.Combine(SystemDrive,"Program Files (x86)");
        yield return Path.Combine(Common,"Microsoft");yield return Path.Combine(Common,"Package Cache");yield return Path.Combine(Local,"Packages");
        yield return Path.Combine(Local,"Microsoft");yield return Path.Combine(Roam,"Microsoft");yield return Path.Combine(Home,".ssh");
        if(!string.IsNullOrWhiteSpace(Pref.Quarantine))yield return Pref.Quarantine;
        foreach(var x in Pref.Exclusions)yield return x;
    }
    public static bool IsProtected(string p,bool rule=false){
        try{
            var root=Path.GetPathRoot(p)!;
            if(!DriveInfo.GetDrives().Any(d=>d.DriveType==DriveType.Fixed&&d.IsReady&&Within(p,d.Name)))return true;
            if(Full(p)==Full(root))return true;
            var name=Path.GetFileName(p);
            if(new[]{"pagefile.sys","hiberfil.sys","swapfile.sys","bootmgr","ntuser.dat","ntuser.dat.log1","ntuser.dat.log2","usrclass.dat"}.Contains(name,StringComparer.OrdinalIgnoreCase))return true;
            if(Within(p,Path.Combine(root,"$Recycle.Bin"))||Within(p,Path.Combine(root,"System Volume Information"))||Within(p,Path.Combine(root,"Recovery"))||Within(p,Path.Combine(root,"Windows"))||Within(p,Path.Combine(root,"Program Files"))||Within(p,Path.Combine(root,"Program Files (x86)"))) {
                if(!rule||!Within(p,Path.Combine(Win,"Temp")))return true;
            }
            foreach(var x in ProtectedRoots()) if(Within(p,x)){
                if(rule&&x==Win&&Within(p,Path.Combine(Win,"Temp")))continue;
                if(rule&&x==Path.Combine(Local,"Microsoft")&&(Within(p,Path.Combine(Local,"Microsoft","Windows","WER","ReportArchive"))||Within(p,Path.Combine(Local,"Microsoft","Edge","User Data"))))continue;
                return true;
            }
            return false;
        }catch{return true;}
    }
    public static bool SafeChain(string p){
        try{
            var full=Path.GetFullPath(p); if(full.StartsWith(@"\\")||full.IndexOf(':',2)>=0)return false;
            for(string? current=full;current!=null;current=Path.GetDirectoryName(current)){
                var a=File.GetAttributes(current);if((a&FileAttributes.ReparsePoint)!=0)return false;
                if(current==Path.GetPathRoot(current))break;
            }return true;
        }catch{return false;}
    }
    // File identity is used to avoid counting hard links twice. Open without following reparse points.
    [StructLayout(LayoutKind.Sequential)] struct Info {
        public uint Attr,CreateLow,CreateHigh,AccessLow,AccessHigh,WriteLow,WriteHigh,Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;
    }
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetFileInformationByHandle(SafeFileHandle h,out Info info);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern SafeFileHandle CreateFileW(string name,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern uint GetCompressedFileSizeW(string name,out uint high);
    public static Entry? Inspect(string p){
        try{
            if(!SafeChain(p))return null;
            using var h=CreateFileW(p,0,7,IntPtr.Zero,3,0x00200000,IntPtr.Zero);
            if(h.IsInvalid||!GetFileInformationByHandle(h,out var i)||(i.Attr&0x410)!=0)return null;
            long bytes=((long)i.SizeHigh<<32)|i.SizeLow;
            var low=GetCompressedFileSizeW(p,out var high);
            long alloc=low==uint.MaxValue&&Marshal.GetLastWin32Error()!=0?0:((long)high<<32)|low;
            return new(p,bytes,((long)i.WriteHigh<<32)|i.WriteLow,$"{Path.GetPathRoot(p)}:{i.Volume:X8}:{i.IndexHigh:X8}{i.IndexLow:X8}",i.Links,alloc);
        }catch{return null;}
    }
    public static IEnumerable<Entry> Walk(string root,CancellationToken ct,Action<string>? skipped=null,bool exclude=true){
        if(File.Exists(root)){var f=Inspect(root);if(f!=null)yield return f;yield break;}
        if(!Directory.Exists(root)||!SafeChain(root))yield break;
        var dirs=new Stack<string>();dirs.Push(root);
        while(dirs.Count>0){
            ct.ThrowIfCancellationRequested();var d=dirs.Pop();
            if(exclude&&(Within(d,State)||Pref.Exclusions.Any(x=>Within(d,x))||Within(d,Pref.Quarantine)))continue;
            if(!SafeChain(d))continue;
            string[] items;try{items=Directory.GetFileSystemEntries(d);}catch{skipped?.Invoke(d);continue;}
            foreach(var p in items){
                ct.ThrowIfCancellationRequested();
                FileAttributes a;try{a=File.GetAttributes(p);}catch{skipped?.Invoke(p);continue;}
                if((a&FileAttributes.ReparsePoint)!=0){skipped?.Invoke(p);continue;}
                if((a&FileAttributes.Directory)!=0){dirs.Push(p);continue;}
                if(exclude&&(Pref.Exclusions.Any(x=>Within(p,x))||Within(p,Pref.Quarantine)))continue;
                var f=Inspect(p);if(f!=null)yield return f;else skipped?.Invoke(p);
            }
        }
    }
    public static IEnumerable<Rule> Rules(){
        yield return new("Temporary files",Path.Combine(Local,"Temp"),7,true);
        yield return new("Windows temporary files",Path.Combine(Win,"Temp"),7,true);
        yield return new("Crash dumps",Path.Combine(Local,"CrashDumps"),7,true);
        yield return new("DirectX shader cache",Path.Combine(Local,"D3DSCache"),7,true);
        yield return new("Windows error reports",Path.Combine(Local,"Microsoft","Windows","WER","ReportArchive"),14,false);
        foreach(var p in new[]{"NVIDIA\\DXCache","NVIDIA\\GLCache","NVIDIA Corporation\\NV_Cache","AMD\\DxCache","AMD\\GLCache","AMD\\VkCache","pip\\Cache","npm-cache\\_cacache","Yarn\\Cache","NuGet\\v3-cache","UnrealEngine\\Common\\DerivedDataCache"})
            yield return new(p.StartsWith("AMD")||p.StartsWith("NVIDIA")?"GPU cache":"Development cache",Path.Combine(Local,p),7,false);
        foreach(var p in new[]{"Adobe\\Common\\Media Cache Files","Adobe\\Common\\Media Cache","Adobe\\CameraRaw\\Cache"})
            yield return new("Adobe cache",Path.Combine(Roam,p),7,false);
        foreach(var p in new[]{"Adobe\\Common\\Media Cache Files","Adobe\\Common\\Media Cache","Adobe\\CameraRaw\\Cache"})
            yield return new("Adobe cache",Path.Combine(Local,p),7,false);
        foreach(var baseDir in new[]{Path.Combine(Roam,"Adobe","After Effects"),Path.Combine(Local,"Adobe","After Effects")}){
            foreach(var version in Children(baseDir))foreach(var cache in new[]{"Disk Cache","Disk Cache - After Effects","Media Cache","Media Cache Files"})
                yield return new("After Effects cache",Path.Combine(version,cache),7,false);
        }
        foreach(var p in new[]{"discord","discordptb","discordcanary","Slack","Spotify"}){
            foreach(var c in new[]{"Cache","Code Cache","GPUCache"})yield return new("Communication / media cache",Path.Combine(Roam,p,c),7,false);
        }
        foreach(var p in new[]{"Google\\Chrome\\User Data","Microsoft\\Edge\\User Data","BraveSoftware\\Brave-Browser\\User Data","Vivaldi\\User Data"}){
            var b=Path.Combine(Local,p);
            foreach(var profile in Children(b).Where(x=>Path.GetFileName(x)=="Default"||Path.GetFileName(x).StartsWith("Profile ")))
                foreach(var c in new[]{"Cache","Code Cache","GPUCache","ShaderCache"})yield return new("Browser cache",Path.Combine(profile,c),7,false);
        }
        foreach(var profile in Children(Path.Combine(Local,"Mozilla","Firefox","Profiles")))yield return new("Firefox cache",Path.Combine(profile,"cache2"),7,false);
        foreach(var p in new[]{"Opera Stable","Opera GX Stable"})foreach(var c in new[]{"Cache","Code Cache","GPUCache"})
            yield return new("Opera cache",Path.Combine(Roam,"Opera Software",p,c),7,false);
        foreach(var p in new[]{"Steam\\htmlcache","EpicGamesLauncher\\Saved\\webcache","EpicGamesLauncher\\Saved\\webcache_4147","EpicGamesLauncher\\Saved\\webcache_4430","Rockstar Games\\Launcher\\webcache","Ubisoft Game Launcher\\cache","Electronic Arts\\EA Desktop\\QtWebEngine\\Default\\Cache"})
            yield return new("Game launcher cache",Path.Combine(Local,p),7,false);
        foreach(var p in new[]{"Dolphin Emulator\\Cache","RPCS3\\cache","PCSX2\\cache","PPSSPP\\cache"})
            yield return new("Emulator cache",Path.Combine(Roam,p),7,false);
    }
    public static string[] Children(string root){try{return SafeChain(root)?Directory.GetDirectories(root).Where(SafeChain).ToArray():Array.Empty<string>();}catch{return Array.Empty<string>();}}
    public static bool Eligible(Entry f,Rule r)=>Within(f.Path,r.Root)&&!IsProtected(f.Path,true)&&f.Links==1&&DateTime.FromFileTimeUtc(f.Modified)<DateTime.UtcNow.AddDays(-r.Days);
    public static Result Row(Entry f,string cat,string evidence,string risk,bool selected,bool allowed=true)=>new(){Path=f.Path,Category=cat,Evidence=evidence,Risk=risk,Selected=selected&&allowed,Actionable=allowed,Bytes=f.Bytes,Allocated=f.Allocated,File=f};
    public static List<Result> CleanScan(string drive,bool quick,CancellationToken ct,Action<string> progress){
        var list=new List<Result>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var r in Rules().Where(r=>(!quick||r.Quick)&&Within(r.Root,drive))){
            progress(r.Category+" · "+r.Root);
            foreach(var f in Walk(r.Root,ct))if(Eligible(f,r)&&seen.Add(f.Identity))list.Add(Row(f,r.Category,"Known cache path; older than "+r.Days+" days","Regenerable",true));
        }return list;
    }
    public static List<Result> Analyze(string root,CancellationToken ct,Action<string> progress,bool large=false){
        var groups=new Dictionary<string,(long bytes,long alloc)>(StringComparer.OrdinalIgnoreCase);
        var seen=new HashSet<string>();var result=new List<Result>();int n=0,skips=0;
        foreach(var f in Walk(root,ct,_=>skips++)){
            if(!seen.Add(f.Identity))continue;
            if(++n%1000==0)progress($"{n:N0} files · {skips:N0} inaccessible / links skipped");
            if(large){
                if(f.Bytes>=100L*1024*1024)result.Add(Row(f,"Large file","At least 100 MiB","Review manually",false,!IsProtected(f.Path)&&f.Links==1));
            }else{
                var rel=Path.GetRelativePath(root,f.Path);var parts=rel.Split('\\');var key=parts.Length==1?f.Path:Path.Combine(root,parts[0]);
                groups.TryGetValue(key,out var v);groups[key]=(v.bytes+f.Bytes,v.alloc+f.Allocated);
            }
        }
        if(!large)foreach(var g in groups)result.Add(new(){Path=g.Key,Category="Storage",Bytes=g.Value.bytes,Allocated=g.Value.alloc,Evidence="Unique accessible file identities; logical size",Risk="Analysis only"});
        progress($"{n:N0} unique files · {skips:N0} inaccessible / links skipped");return result.OrderByDescending(x=>x.Bytes).ToList();
    }
    public static List<Result> EmptyFolders(string root,CancellationToken ct,Action<string> progress){
        var output=new List<Result>();var pending=new Stack<string>();pending.Push(root);int count=0;
        while(pending.Count>0){
            ct.ThrowIfCancellationRequested();var dir=pending.Pop();
            if(!SafeChain(dir)||(!dir.Equals(root,StringComparison.OrdinalIgnoreCase)&&IsProtected(dir)))continue;
            string[] paths;try{paths=Directory.GetFileSystemEntries(dir);}catch{continue;}
            if(++count%1000==0)progress($"{count:N0} directories checked");
            if(paths.Length==0&&!IsProtected(dir))output.Add(new(){Path=dir,Category="Empty folder",Risk="Review only",Evidence="No directory entries at scan time"});
            foreach(var child in paths){try{var a=File.GetAttributes(child);if((a&FileAttributes.Directory)!=0&&(a&FileAttributes.ReparsePoint)==0)pending.Push(child);}catch{}}
        }return output;
    }
    public static List<Result> Duplicates(string root,CancellationToken ct,Action<string> progress){
        var seen=new HashSet<string>();var groups=new Dictionary<long,List<Entry>>();
        foreach(var f in Walk(root,ct)){
            if(f.Bytes<1024*1024||f.Links!=1||IsProtected(f.Path)||!seen.Add(f.Identity))continue;
            if(!groups.TryGetValue(f.Bytes,out var g))groups[f.Bytes]=g=new();g.Add(f);
        }
        var results=new List<Result>();
        foreach(var g in groups.Values.Where(x=>x.Count>1)){
            ct.ThrowIfCancellationRequested();var hashes=new Dictionary<string,List<Entry>>();
            foreach(var f in g){
                ct.ThrowIfCancellationRequested();progress("Hashing "+f.Path);
                try{using var s=File.OpenRead(f.Path);using var sha=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);var buffer=new byte[1024*1024];int read;while((read=s.Read(buffer))>0){ct.ThrowIfCancellationRequested();sha.AppendData(buffer,0,read);}var hash=Convert.ToHexString(sha.GetHashAndReset());
                    var current=Inspect(f.Path);if(current!=f)continue;
                    if(!hashes.TryGetValue(hash,out var list))hashes[hash]=list=new();list.Add(f);
                }catch(OperationCanceledException){throw;}catch{}
            }
            foreach(var h in hashes.Where(x=>x.Value.Count>1))foreach(var f in h.Value.OrderBy(x=>x.Path))results.Add(Row(f,"Duplicate","SHA-256 "+h.Key,"Review; never select every copy",false));
        }return results;
    }
    public static List<Installed> Apps(){
        var a=new List<Installed>();
        foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}){
            try{using var root=RegistryKey.OpenBaseKey(hive,view);using var key=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");if(key==null)continue;
                foreach(var n in key.GetSubKeyNames()){using var k=key.OpenSubKey(n);if(k==null||Convert.ToString(k.GetValue("SystemComponent"))=="1")continue;
                    string V(string x)=>Convert.ToString(k.GetValue(x))??"";var name=V("DisplayName");if(name.Length==0)continue;
                    a.Add(new(name,V("Publisher"),V("InstallLocation"),n,hive+" "+view,V("UninstallString"),V("QuietUninstallString")));
                }
            }catch{}
        }return a.DistinctBy(x=>(x.Name,x.Location,x.Uninstall)).OrderBy(x=>x.Name).ToList();
    }
    static string Normalize(string s)=>new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    public static List<Result> Smart(string target,CancellationToken ct,Action<string> progress){
        var list=new List<Result>();var seen=new HashSet<string>();target=Path.GetFullPath(target);
        if(!SafeChain(target)||Full(target)==Full(Path.GetPathRoot(target)!)||new[]{Home,Local,Roam,Common,Path.Combine(Home,"AppData"),Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Path.Combine(Home,"Desktop"),Path.Combine(Home,"Downloads"),Path.Combine(Home,"Saved Games")}.Any(x=>!string.IsNullOrWhiteSpace(x)&&Full(x).Equals(Full(target),StringComparison.OrdinalIgnoreCase)))throw new InvalidOperationException("Choose a specific existing file or application folder, not a drive root or link.");
        var name=Directory.Exists(target)?Path.GetFileName(Full(target)):Path.GetFileNameWithoutExtension(target);
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase){Normalize(name)};
        if(File.Exists(target)&&Path.GetExtension(target).Equals(".exe",StringComparison.OrdinalIgnoreCase)){
            var info=System.Diagnostics.FileVersionInfo.GetVersionInfo(target);
            foreach(var n in new[]{info.ProductName,info.FileDescription,info.InternalName})if(!string.IsNullOrWhiteSpace(n)&&Normalize(n).Length>=4)names.Add(Normalize(n));
        }
        var apps=Apps().Where(a=>!string.IsNullOrWhiteSpace(a.Location)&&Within(target,a.Location)).ToList();
        foreach(var a in apps)if(Normalize(a.Name).Length>=4)names.Add(Normalize(a.Name));
        void Add(string path,string evidence,bool confirmed){
            if(!File.Exists(path)&&!Directory.Exists(path))return;
            progress(path);
            foreach(var f in Walk(path,ct))if(seen.Add(f.Identity)){
                bool allowed=!IsProtected(f.Path)&&f.Links==1;
                list.Add(Row(f,confirmed?"Selected target":"Associated candidate",evidence,allowed?(confirmed?"Explicit target · review":"Possible personal / shared data · review"):"Protected",false,allowed));
            }
        }
        Add(target,"Selected path",true);
        var roots=new List<string>{Local,Roam,Common,Path.Combine(Home,"AppData","LocalLow"),Path.Combine(Home,"Saved Games"),Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Path.Combine(Home,"My Games"),Path.Combine(Local,"Temp")};
        foreach(var d in Free().Keys){roots.Add(d);roots.Add(Path.Combine(d,"Games"));roots.Add(Path.Combine(d,"Applications"));roots.Add(Path.Combine(d,"Apps"));}
        foreach(var root in roots.Distinct(StringComparer.OrdinalIgnoreCase)){
            foreach(var p in Children(root)){
                ct.ThrowIfCancellationRequested();
                if(names.Contains(Normalize(Path.GetFileName(p)))&&Normalize(Path.GetFileName(p)).Length>=4&&!Within(p,target))Add(p,"Exact normalized folder name; association not proven",false);
                if(root==Local||root==Roam||root==Common)foreach(var sub in Children(p)){
                    if(names.Contains(Normalize(Path.GetFileName(sub)))&&Normalize(Path.GetFileName(sub)).Length>=4&&!Within(sub,target))Add(sub,"Exact nested app name; association not proven",false);
                }
            }
        }
        foreach(var a in apps)list.Add(new(){Path=a.Location,Category="Installed app record",Evidence=a.Name+" · "+a.Hive+" · use official uninstaller",Risk="Information only"});
        return list;
    }
    public static List<Result> Leftovers(CancellationToken ct,Action<string> progress){
        var apps=Apps();var installed=apps.Select(a=>Normalize(a.Name)).Concat(apps.Where(a=>!string.IsNullOrWhiteSpace(a.Location)).Select(a=>Normalize(Path.GetFileName(Full(a.Location))))).ToHashSet();
        var result=new List<Result>();
        foreach(var root in new[]{Local,Roam,Common})foreach(var p in Children(root)){
            ct.ThrowIfCancellationRequested();if(IsProtected(p)||installed.Contains(Normalize(Path.GetFileName(p))))continue;
            try{if(Directory.GetLastWriteTimeUtc(p)>DateTime.UtcNow.AddDays(-90))continue;}catch{continue;}
            progress(p);long bytes=0;var seen=new HashSet<string>();foreach(var f in Walk(p,ct))if(seen.Add(f.Identity))bytes+=f.Bytes;
            if(bytes>0)result.Add(new(){Path=p,Category="Unverified leftover candidate",Bytes=bytes,Risk="Not proof of uninstall; inspect with Smart Removal",Evidence="No exact installed-name match; folder last changed over 90 days ago"});
        }return result.OrderByDescending(x=>x.Bytes).ToList();
    }
    public static Report Remove(IEnumerable<Result> rows,string mode,CancellationToken ct,Action<string> progress,bool scheduled=false){
        var before=Free();int done=0,skipped=0;var notes=new List<string>();var rules=Rules().ToList();var unique=new HashSet<string>();
        var selected=rows.Where(r=>r.Selected&&r.Actionable&&r.File!=null).ToList();
        var duplicateGroups=selected.Where(r=>r.Category=="Duplicate").GroupBy(r=>r.Evidence);
        // Duplicate deletion is deliberately disallowed in permanent mode; a user must retain another verified copy.
        var all=rows.ToList();
        var blocked=duplicateGroups.Where(g=>mode=="Permanent"||!all.Any(r=>r.Evidence==g.Key&&!r.Selected&&r.File!=null&&Inspect(r.Path)==r.File)).Select(g=>g.Key).ToHashSet();
        foreach(var r in selected){
            if(ct.IsCancellationRequested){notes.Add("Cancelled; remaining files unchanged.");break;}
            var f=r.File!;progress(f.Path);
            try{
                bool known=rules.Any(rule=>Eligible(f,rule)&&(!scheduled||rule.Quick));
                if((scheduled&&!known)||IsProtected(f.Path,known)||!SafeChain(f.Path)||Inspect(f.Path)!=f||f.Links!=1||!unique.Add(f.Identity)||blocked.Contains(r.Evidence))throw new IOException("Protected, changed, shared, duplicate group without retained copy, or no longer eligible.");
                if(mode=="Permanent"&&!known)throw new IOException("Permanent deletion is limited to known cache rules; use Recycle or Quarantine for other files.");
                if(mode=="Recycle"){
                    FileSystem.DeleteFile(f.Path,UIOption.OnlyErrorDialogs,RecycleOption.SendToRecycleBin,UICancelOption.ThrowException);
                }else if(mode=="Quarantine"){
                    if(string.IsNullOrWhiteSpace(Pref.Quarantine)||!Directory.Exists(Pref.Quarantine)||!SafeChain(Pref.Quarantine)||Within(f.Path,Pref.Quarantine))throw new IOException("Choose an existing safe quarantine folder in Settings.");
                    var dest=Path.Combine(Pref.Quarantine,Guid.NewGuid().ToString("N")+"_"+Path.GetFileName(f.Path));
                    // Same-volume move only; cross-volume migration is a separate operation.
                    if(!string.Equals(Path.GetPathRoot(dest),Path.GetPathRoot(f.Path),StringComparison.OrdinalIgnoreCase))throw new IOException("Quarantine must be on the same drive.");
                    File.Move(f.Path,dest);notes.Add("Quarantine: "+dest+" <- "+f.Path);
                }else {
                    // Delete by handle: identity is checked again while holding the exact object.
                    DeleteExact(f);
                }
                done++;if(mode!="Quarantine")notes.Add("Removed: "+f.Path);
            }catch(Exception e){skipped++;notes.Add("Skipped: "+f.Path+" · "+e.Message);}
        }
        var report=new Report(DateTime.Now,mode,before,Free(),done,skipped,notes);Log(report);Record();return report;
    }
    [StructLayout(LayoutKind.Sequential)] struct Disposition{[MarshalAs(UnmanagedType.Bool)]public bool Delete;}
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool SetFileInformationByHandle(SafeFileHandle h,int cls,ref Disposition info,uint size);
    static void DeleteExact(Entry f){
        using var h=CreateFileW(f.Path,0x10000,1,IntPtr.Zero,3,0x00200000,IntPtr.Zero);
        if(h.IsInvalid||!GetFileInformationByHandle(h,out var i))throw new IOException("File is locked or inaccessible.");
        var id=$"{Path.GetPathRoot(f.Path)}:{i.Volume:X8}:{i.IndexHigh:X8}{i.IndexLow:X8}";
        if(id!=f.Identity||i.Links!=1||(i.Attr&0x410)!=0||(((long)i.WriteHigh<<32)|i.WriteLow)!=f.Modified||(((long)i.SizeHigh<<32)|i.SizeLow)!=f.Bytes||!SafeChain(f.Path))throw new IOException("File changed.");
        var disposition=new Disposition{Delete=true};if(!SetFileInformationByHandle(h,4,ref disposition,(uint)Marshal.SizeOf<Disposition>()))throw new IOException("Windows refused deletion.");
    }
}
