using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Win32;
class FakeKey:IDisposable {
    public static string fail="";
    public static string Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sim-"+Guid.NewGuid().ToString("N"));
    static Dictionary<RegistryView,FakeKey> views=new Dictionary<RegistryView,FakeKey>();
    public static FakeKey OpenBaseKey(RegistryHive ignored,RegistryView view) {
        if(!views.ContainsKey(view))views[view]=new FakeKey();
        return views[view];
    }
    readonly Dictionary<string,FakeKey> kids=new Dictionary<string,FakeKey>();
    readonly Dictionary<string,object> props=new Dictionary<string,object>();
    public int ValueCount{get{return props.Count;}}
    public int SubKeyCount{get{return kids.Count;}}
    public void Dispose(){}
    public FakeKey OpenSubKey(string k,bool rw=false){return kids.ContainsKey(k)?kids[k]:null;}
    public FakeKey CreateSubKey(string k){return kids.ContainsKey(k)?kids[k]:(kids[k]=new FakeKey());}
    public object GetValue(string k,object alt=null){return props.ContainsKey(k)?props[k]:alt;}
    public RegistryValueKind GetValueKind(string k){return RegistryValueKind.String;}
    public void SetValue(string k,object value,RegistryValueKind type=RegistryValueKind.String){
       if(fail!=""&&value.ToString().Contains(fail)){fail="";throw new IOException("simulated failure");} props[k]=value;
    }
    public void DeleteSubKeyTree(string name,bool ignore){kids.Remove(name);}
}
class MockRegistry{
    public static void Profile(RegistryView v,int op){Package.SimProfile(v,op);}
}
internal static partial class Package{
    static string Fault="";
    static void Check(bool c,string m){if(!c)throw new Exception(m);}
    internal static void SimProfile(RegistryView v,int op){
        using(var h=Local(v)){
            if(Fault==v.ToString()+op){Fault="";throw new IOException("profile failure");}
            string category=Math.Abs(op)==1?Keyboard:Tray;
            var a=TipRoot+@"\Category\Category\"+category+@"\"+Tip;
            var b=TipRoot+@"\Category\Item\"+Tip+@"\"+category;
            if(op<0){h.DeleteSubKeyTree(a,false);h.DeleteSubKeyTree(b,false);}
            else{h.CreateSubKey(a);h.CreateSubKey(b);}
            if(op==1){var k=h.CreateSubKey(Language);k.SetValue("Description",AppName);k.SetValue("IconFile",Host);k.SetValue("IconIndex",0);}
            if(op==-1)h.DeleteSubKeyTree(Language,false);
        }
    }
    static void Old(string ver){
        string id=BrokerOf(ver),host=Path.Combine(ArchiveRoot(ver,false),"ScrollHost.exe");
        if(id!=null)foreach(var v in Views)using(var h=Local(v)){
            var k=h.CreateSubKey(Com+id);k.SetValue("ScrollOwner","ScrollPinyin."+ver);k.SetValue("","legacy");
            var sub=k.CreateSubKey("LocalServer32");sub.SetValue("",Server(host));sub.SetValue("ServerExecutable",host);
        }
        for(int i=0;i<Historical.Length;i++){
            var part=Historical[i].Split('|')[0];
            if(!part.StartsWith(ver+"/"))continue;
            var s=part.Split('/');
            string dir=ArchiveRoot(ver,s[1]=="32");Directory.CreateDirectory(dir);
            var bytes=System.Text.Encoding.UTF8.GetBytes(part);
            File.WriteAllBytes(Path.Combine(dir,s[2]),bytes);
            using(var hash=System.Security.Cryptography.SHA256.Create())
                Historical[i]=part+"|"+BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","");
        }
    }
    [STAThread]static int Main(){
        try{
            Directory.CreateDirectory(FakeKey.Folder);
            foreach(var bit in new[]{"32","64","menu"})Directory.CreateDirectory(Path.Combine(FakeKey.Folder,bit));
            Check(State()==0,"empty");
            foreach(string error in new[]{"Scroll32.dll","ScrollHost.exe","profile"}){
                if(error=="profile")Fault="Registry323";else FakeKey.fail=error;
                bool thrown=false;try{Apply("install");}catch(IOException){thrown=true;}
                Check(thrown&&State()==0,"rollback "+error);
            }
            Check(Apply("install")==0&&State()==2&&Leftovers().Length==0,"installed");
            Check(Apply("install")==0&&State()==2,"idempotent");
            File.Delete(Target("Probe32.exe"));Check(State()==1&&Apply("install")==0&&State()==2,"missing probe");
            Local(RegistryView.Registry32).DeleteSubKeyTree(Com+Tip,false);
            Check(State()==1&&Apply("install")==0&&State()==2,"missing COM");
            SimProfile(RegistryView.Registry64,-3);
            Check(State()==1&&Apply("install")==0&&State()==2,"tray");
            Console.WriteLine("Isolated fresh install, registration rollback, re-run, missing file/COM and tray repair OK");
            foreach(var ver in Editions)Old(ver);
            Check(Leftovers().Length==5,"old groups");
            string unexpected=Path.Combine(ArchiveRoot("1.2",false),"personal.txt");File.WriteAllText(unexpected,"leave");
            string changed=Path.Combine(ArchiveRoot("1.1",false),"ScrollHost.exe");File.WriteAllText(changed,"modified");
            string locked=Path.Combine(ArchiveRoot("1.3",false),"Scroll64.dll");
            using(var hold=new FileStream(locked,FileMode.Open,FileAccess.Read,FileShare.None)){
                Check(Apply("tidy")==22&&State()==2&&Leftovers().Length==3,"protected unknown, modified & locked");
            }
            Check(File.ReadAllText(unexpected)=="leave"&&File.ReadAllText(changed)=="modified","foreign file altered");
            File.Delete(unexpected);Old("1.1");
            Check(Apply("tidy")==0&&State()==2&&Leftovers().Length==0,"cleanup");
            Check(Apply("tidy")==0&&State()==2,"repeat cleanup");
            Console.WriteLine("5-version cleanup, 20 fixture files, unknowns, locks, 4 legacy registrations and retry OK");
            Fault="Registry32-1";bool fail=false;
            try{Apply("remove");}catch(IOException){fail=true;}
            Check(fail&&State()==2,"uninstall rollback");
            using(var hold=new FileStream(LiveModule(),FileMode.Open,FileAccess.Read,FileShare.Read)){
                Check(Apply("remove")==22&&State()==0&&Exists,"busy dll");
            }
            Check(Apply("remove")==0&&!Exists&&State()==0,"uninstall retry");
            Check(Apply("install")==0&&State()==2,"reinstall");
            Console.WriteLine("Removal fault rollback, busy DLL, removal retry, clean reinstall OK");
            Directory.CreateDirectory(Home.Parent);
            Check(Home.Deploy()==""&&File.Exists(Home.Exe),"deploy settings replica and shortcut");
            Check(Home.Deploy()==""&&Home.Remove()&&!File.Exists(Home.Exe),"repeat deploy and home remove");
            Directory.CreateDirectory(Home.Folder);File.WriteAllText(Home.Exe,"different");
            bool conflict=false;try{Home.CheckHome();}catch(IOException){conflict=true;}
            Check(conflict&&!Home.Remove()&&File.ReadAllText(Home.Exe)=="different","guard");
            Console.WriteLine("User copy, start shortcut, cleanup and refusal to overwrite unknown application OK");
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
