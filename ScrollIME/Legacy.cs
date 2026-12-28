using System;
using System.IO;
using Microsoft.Win32;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Diagnostics;
internal static partial class Package {
    // Historical local builds only. No wildcard deletion and no scan of Weasel or user data.
    static readonly string[] Historical={
        "1.1/64/Probe64.exe|8A1EAFD40F3D1EEC3BC945363EEE4318C791D1D162C81CAFDC20365982DC1FAD",
        "1.1/64/Scroll64.dll|D7C6935D9FBC44B257D19256621EFEBDEDAD6C031328DAAB19080E30640D0F28",
        "1.1/64/ScrollHost.exe|19A261FBB92036AF61FF196B69D353A5A26EDE65FB65CAF49D10FFFF1BA6BD60",
        "1.2/64/Probe64.exe|5C93C1C3F643523D1D2F848BE1F64DFE2EB442028FDB8602714833803CD1BFFF",
        "1.2/64/Scroll64.dll|71280F07474B5E79915E145F3C971B7DD41D86A685E28A22427C7AD15670CEB3",
        "1.2/64/ScrollHost.exe|0F7336EA0A5220ECD62CB51E006788FF4B5BEBBCA75B1D70A9E188E3C8D492CF",
        "1.2.1/64/Scroll64.dll|A6869BC4CD0BB010449176F6C85DF8DD8B48BC0EB74F59536E58F5F657A70E7E",
        "1.2.2/64/Scroll64.dll|17A2A8EB5827C19191D9D4AF63E86DF45FC276B69A78537B70D8ECB2598C6E7D",
        "1.3/64/Probe64.exe|57C0FC117843D903383575D238401D39C2142FC3DDA23B029DF3760EBF8D751E",
        "1.3/64/Scroll64.dll|3EF0347520CB6A9C277294F6AF6093EE1EBA00F6BE8E26B813B6DC27E971A468",
        "1.3/64/ScrollHost.exe|6F83D9FE5E4280598622FB5B7D50822569935C87FBB1862593AC61A8E8F45A13",
        "1.1/32/Probe32.exe|69AF693F47C6F90D2A4E401036C52ADB1A4EB3AFD10E5BB8CB5BCA9692E10333",
        "1.1/32/Scroll32.dll|BD34C90E42A7E26DBAE537712160071F413CB466ED51724D7ABF1B103824F4AF",
        "1.2/32/Probe32.exe|89297E6B71BC2EB1AA43452FFD9465E9016C8BD0FC03D4706914BD54C5E1CF6C",
        "1.2/32/Scroll32.dll|87D95FDFC194F42977ADD9F6E776C8D47BF89E387A1C113DCCA1734577F78245",
        "1.2.1/32/Scroll32.dll|99099842248BDAAF55FA9CB5555E506AFE64F771F14DB27FE4D9A112AE1E0E7D",
        "1.2.2/32/Category32.exe|9F5D9C0A9309CF0E6C326D8AE9C3D08459BFEBFC537BC5D29AC97784F9286CC2",
        "1.2.2/32/Scroll32.dll|554A2362D40E6FB68D30913553A0637B7246F0859C77F313AA08052A915C23EB",
        "1.3/32/Probe32.exe|284234D7491713198E08017436EBC8F96B47B6B4FAC1454D02C7BEE6C8377CDB",
        "1.3/32/Scroll32.dll|353D212F75CECA59D02F413F4E8D1DD840797B9E07C53396DDA84E7EB77C7D38",
    };
    internal static readonly string[] Editions={"1.1","1.2","1.2.1","1.2.2","1.3"};
    class OldFile{
        internal string PathName,Hash;
        public bool Exact(){
            if(!File.Exists(PathName)||Reparse(PathName))return false;
            using(var s=File.OpenRead(PathName))using(var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(s)).Replace("-","")==Hash;
        }
    }
    static string ArchiveRoot(string ver,bool x86){
        Require(Editions.Contains(ver),"版本不受支持。");return Path.Combine(Base(x86),"ScrollPinyin-"+ver);
    }
    static string BrokerOf(string ver){return ver=="1.1"?"{DF7BDEE8-B434-4591-8690-2E07D075B922}":
            ver=="1.2"?"{7DEA5EE2-211D-4719-8F0B-B5CDE13F4DDF}":null;}
    static bool Registered(string ver){
        string id=BrokerOf(ver);
        if(id!=null)foreach(var v in Views)using(var h=Local(v))if(KeyExists(h,Com+id))return true;
        return false;
    }
    internal static bool Left(string v){return Directory.Exists(ArchiveRoot(v,false))||Directory.Exists(ArchiveRoot(v,true))||Registered(v);}
    internal static string[] Leftovers(){return Editions.Where(Left).ToArray();}
    static HashSet<string> InUse(){
        var set=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
#if !FIXTURE
        // Only check input-service processes. Never terminate an editor, an input client or a host.
        foreach(var p in Process.GetProcessesByName("ScrollHost"))using(p){
            try{set.Add(p.MainModule.FileName);}catch{}
        }
#endif
        return set;
    }
    static bool Retire(string version,HashSet<string> busy){
        var files=new List<OldFile>();
        foreach(bool x in new[]{false,true}){
            string dir=ArchiveRoot(version,x);Guard(dir);
            if(!Directory.Exists(dir))continue;
            foreach(var path in Directory.GetFileSystemEntries(dir)){
                string prefix=version+"/"+(x?"32":"64")+"/"+Path.GetFileName(path)+"|";
                string match=Historical.FirstOrDefault(s=>s.StartsWith(prefix,StringComparison.Ordinal));
                if(match==null||Directory.Exists(path)||busy.Contains(path))return false;
                var f=new OldFile{PathName=path,Hash=match.Substring(prefix.Length)};
                if(!f.Exact())return false;
                files.Add(f);
            }
        }
        // If a legacy DLL is still loaded, retain its service too. The new registration never points at them.
        foreach(var item in files)using(var held=new FileStream(item.PathName,FileMode.Open,FileAccess.Read,FileShare.None)){}
        string id=BrokerOf(version);
        string host=Path.Combine(ArchiveRoot(version,false),"ScrollHost.exe");
        if(id!=null)foreach(var v in Views)using(var h=Local(v))ComEntry(h,v,id,"ScrollPinyin."+version,host);
        foreach(var item in files.Where(f=>f.PathName.EndsWith(".dll",StringComparison.OrdinalIgnoreCase))){
            if(!item.Exact()||!DeleteFile(item.PathName))return false;
        }
        if(id!=null)foreach(var v in Views)using(var h=Local(v)){
            if(ComEntry(h,v,id,"ScrollPinyin."+version,host))h.DeleteSubKeyTree(Com+id,false);
        }
        foreach(var item in files.Where(f=>!f.PathName.EndsWith(".dll",StringComparison.OrdinalIgnoreCase))){
            if(!item.Exact()||!DeleteFile(item.PathName))return false;
        }
        return Empty(ArchiveRoot(version,false))&Empty(ArchiveRoot(version,true));
    }
    static int Clean(){
        Require(State()==2,"请先修复 1.4.0 输入组件。");
        var loaded=InUse();
        foreach(var version in Editions){
            if(!Left(version))continue;
            Require(State()==2,"当前注册发生变化，已停止。");
            try{Retire(version,loaded);}
            catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidOperationException){}
        }
        Require(State()==2,"组件复查未通过。");
        return Leftovers().Length==0?0:22;
    }
}
