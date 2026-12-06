using System.IO;
namespace Sweeply;
public static class SelfTest {
    public static int Run(){
        var root=Path.Combine(Path.GetTempPath(),"Sweeply-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            void Assert(bool b,string m){if(!b)throw new Exception(m);}
            var sub=Path.Combine(root,"sample");Directory.CreateDirectory(sub);
            var path=Path.Combine(sub,"cache.tmp");File.WriteAllText(path,"test data");File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddDays(-10));
            Assert(Engine.Within(path,root),"Containment failed");Assert(!Engine.Within(root+"-other",root),"Sibling accepted");
            Assert(Engine.IsProtected(Path.Combine(Engine.Win,"System32","kernel32.dll")),"Windows not protected");
            Assert(Engine.IsProtected(Path.Combine(Engine.SystemDrive,"pagefile.sys")),"Page file not protected");
            Assert(Engine.SafeChain(path),"Ordinary file rejected");
            var entry=Engine.Inspect(path)??throw new Exception("File inspection failed");
            Assert(entry.Bytes==9&&entry.Links==1,"File metadata wrong");
            Assert(Engine.Walk(root,CancellationToken.None).Count()==1,"Scan wrong");
            Assert(Engine.Eligible(entry,new Rule("test",sub,7,true)),"Old cache rejected");
            Assert(!Engine.Eligible(entry,new Rule("test",sub,30,true)),"New cache accepted");
            var old=Engine.Pref.Exclusions.ToList();Engine.Pref.Exclusions.Add(sub);
            Assert(Engine.IsProtected(path,true),"Exclusion bypassed");Assert(!Engine.Walk(root,CancellationToken.None).Any(),"Exclusion scan bypassed");Engine.Pref.Exclusions=old;
            File.AppendAllText(path," changed");Assert(Engine.Inspect(path)!=entry,"Modified file not detected");
            try{var link=Path.Combine(root,"link");Directory.CreateSymbolicLink(link,sub);Assert(!Engine.SafeChain(link),"Link accepted");Assert(!Engine.Walk(root,CancellationToken.None).Any(f=>Engine.Within(f.Path,link)),"Link traversed");Directory.Delete(link);}catch(UnauthorizedAccessException){}catch(IOException){}
            File.WriteAllBytes(Path.Combine(sub,"copy1.bin"),new byte[1024*1024]);File.WriteAllBytes(Path.Combine(sub,"copy2.bin"),new byte[1024*1024]);
            var dup=Engine.Duplicates(root,CancellationToken.None,_=>{});Assert(dup.Count==2&&dup.All(x=>!x.Selected),"Duplicate review failed");
            File.WriteAllText(Path.Combine(root,"test-result.txt"),"PASS");
            return 0;
        }catch(Exception ex){try{File.WriteAllText(Path.Combine(Path.GetTempPath(),"Sweeply-self-test-error.txt"),ex.ToString());}catch{}return 1;}
        finally{try{Directory.Delete(root,true);}catch{}}
    }
}