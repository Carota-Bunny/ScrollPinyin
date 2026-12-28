using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace ScrollLab {
    // Copy only the deployed scheme assets. Never run librime against the source profile.
    sealed class Profile : IDisposable {
        public readonly string Source, Home, Shared, Build, Logs, EngineFile;
        public readonly string Owner;
        public readonly bool Persistent;
        FileStream lease;
        const string Owned="ScrollPinyin/learning/v1";
        static void PlainDirectory(string path) {
            Directory.CreateDirectory(path);
            if(Link(path))throw new IOException("卷轴词频目录不接受链接。");
        }
        static void InspectTree(string root) {
            if(Link(root))throw new IOException("检测到数据链接，请确认个人词频目录。");
            foreach(string entry in Directory.GetFileSystemEntries(root)) {
                if(Link(entry))throw new IOException("检测到数据链接，请确认个人词频目录。");
                if(Directory.Exists(entry))InspectTree(entry);
            }
        }
        public const string EngineHash = "61F5793A3DFFD532B06CD9AEF4DB0314C4ABCBF75D007E4B4DA813BD910C7E62";
        public static string Hash(string path) {
            using (var f = File.OpenRead(path)) using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","");
        }
        static string Env(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }
        static string Join(params string[] s) { return Path.Combine(s); }
        static bool Link(string path) { return (File.GetAttributes(path) & FileAttributes.ReparsePoint)!=0; }
        static void Copy(string source, string dest) {
            if (!File.Exists(source) || Link(source)) throw new IOException("找不到所需的本地数据，或数据是链接文件。\n" + source);
            PlainDirectory(Path.GetDirectoryName(dest));
            var existing=new FileInfo(dest);
            var origin=new FileInfo(source);
            if(existing.Exists) {
                if(Link(dest))throw new IOException("发现链接，已停止更新数据。");
                if(existing.Length==origin.Length&&existing.LastWriteTimeUtc==origin.LastWriteTimeUtc&&
                   (origin.Length>1024*1024||Hash(source)==Hash(dest)))return;
            }
            // Never truncate a live file in place. The only DB copies occur at initial seeding.
            string stage=dest+"."+Guid.NewGuid().ToString("N")+".part";
            try {
                using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,131072))
                using(var output=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072))
                    input.CopyTo(output,131072);
                if(new FileInfo(stage).Length!=origin.Length||File.GetLastWriteTimeUtc(source)!=origin.LastWriteTimeUtc)
                    throw new IOException("原词库正在变化，请部署完成后重试。");
                File.SetLastWriteTimeUtc(stage,origin.LastWriteTimeUtc);
                if(existing.Exists)File.Replace(stage,dest,null);else File.Move(stage,dest);
            } finally {if(File.Exists(stage)&&!Link(stage))File.Delete(stage);}
        }
        static void Tree(string source,string dest, string extensions) {
            if (Link(source)) throw new IOException("请使用本地数据目录。");
            PlainDirectory(dest);
            foreach(string file in Directory.GetFiles(source)) {
                if (extensions.Split('|').Contains(Path.GetExtension(file).ToLowerInvariant()))
                    Copy(file,Join(dest,Path.GetFileName(file)));
            }
            foreach (string folder in Directory.GetDirectories(source))
                if(!Link(folder) && !Path.GetFileName(folder).StartsWith(".")) Tree(folder,Join(dest,Path.GetFileName(folder)),extensions);
        }
        static readonly string[] Required = {"default.yaml","weasel.yaml","rime_ice.schema.yaml","rime_ice.table.bin","rime_ice.prism.bin","melt_eng.schema.yaml","radical_pinyin.schema.yaml"};
        static string FindEngine() {
            // This code only runs in the unelevated host. Never load a DLL from the working directory.
            var chosen = Environment.GetEnvironmentVariable("SCROLLPINYIN_WEASEL_DIR");
            var folders = new List<string>();
            if(!String.IsNullOrWhiteSpace(chosen)){
                if(!Regex.IsMatch(chosen,@"^[a-zA-Z]:[\\/]"))
                    throw new IOException("SCROLLPINYIN_WEASEL_DIR 应指向本地绝对路径。");
                folders.Add(Path.GetFullPath(chosen));
            } else {
                foreach(var place in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86}){
                    var baseDir=Env(place);
                    if(!String.IsNullOrEmpty(baseDir))folders.Add(Join(baseDir,"Rime","weasel-0.18.0"));
                }
            }
            foreach(var folder in folders) {
                var file=Join(folder,"rime.dll");
                if(File.Exists(file)&&!Link(folder)&&!Link(file)&&Hash(file)==EngineHash)return file;
            }
            throw new IOException("需要匹配的小狼毫 0.18.0 x64 内核。请检查安装位置、SCROLLPINYIN_WEASEL_DIR 和 rime.dll 的 SHA-256。");
        }
        public Profile(bool persistent=false,string testRoot=null) {
            Source = Join(Env(Environment.SpecialFolder.ApplicationData),"Rime");
            EngineFile = FindEngine();
            Owner = "RimeScroll-" + Guid.NewGuid().ToString("N");
            Persistent=persistent;
            string root=null,final=null;
            bool seed=true;
            try {
                if(Persistent) {
                    root=Join(Env(Environment.SpecialFolder.LocalApplicationData),"ScrollPinyin");
#if LAB
                    if(testRoot==null)throw new InvalidOperationException("测试不能访问实际学习目录。");
                    root=Path.GetFullPath(testRoot);
#endif
                    PlainDirectory(root);
                    string lockPath=Join(root,"learning.lock");
                    if(File.Exists(lockPath)&&Link(lockPath))throw new IOException("无法确认词频锁。");
                    lease=new FileStream(lockPath,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
                    final=Join(root,"UserData");
                    seed=!Directory.Exists(final);
                    Home=seed?Join(root,"Init-"+Guid.NewGuid().ToString("N")):final;
                } else Home=Path.GetFullPath(Join(Path.GetTempPath(),Owner));
                if((seed&&Directory.Exists(Home))||Home.StartsWith(Source+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                    throw new IOException("无法建立独立数据目录。");
                PlainDirectory(Home);
                if(Persistent&&!seed) {
                    InspectTree(Home);
                    if(File.ReadAllText(Join(Home,".owner"))!=Owned)throw new IOException("词频目录来源不明，已停止。");
                }else File.WriteAllText(Join(Home,Persistent?".owner":".session"),Persistent?Owned:Owner);
                Build=Join(Home,"build"); Shared=Join(Home,"shared"); Logs=Join(Home,"logs");
                PlainDirectory(Logs);PlainDirectory(Shared);PlainDirectory(Join(Shared,"build"));
                var build=Join(Source,"build");
                foreach(var file in Required)
                    if(!File.Exists(Join(build,file))) throw new IOException("本机缺少雾凇拼音已编译的文件。\n" + file);
                var stamp = Directory.GetLastWriteTimeUtc(build);
                foreach (string file in Directory.GetFiles(build)) {
                    var name=Path.GetFileName(file);
                    if(Regex.IsMatch(name,@"^(?:(?:rime_ice|melt_eng|radical_pinyin)\.(?:schema\.yaml|(?:prism|reverse|table)\.bin)|(?:default|weasel)\.yaml)$"))
                        Copy(file,Join(Build,name));
                }
                foreach(var file in new[]{"custom_phrase.txt",@"en_dicts\cn_en.txt"}) {
                    if(File.Exists(Join(Source,file))) Copy(Join(Source,file),Join(Home,file));
                }
                if(Directory.Exists(Join(Source,"lua")))
                    Tree(Join(Source,"lua"),Join(Home,"lua"),".lua|.txt|.json|.db");
                if(Directory.Exists(Join(Source,"opencc")))
                    Tree(Join(Source,"opencc"),Join(Home,"opencc"),".json|.txt|.ocd2|.ocd");
                Tree(Join(Path.GetDirectoryName(EngineFile),"data","opencc"), Join(Shared,"opencc"), ".json|.txt|.ocd2|.ocd");
                if(stamp!=Directory.GetLastWriteTimeUtc(build)) throw new IOException("小狼毫正在部署，请待部署完成后再次试写。");
                foreach(var file in Required) {
                    var a=new FileInfo(Join(build,file));
                    if(a.Length!=new FileInfo(Join(Build,file)).Length ||
                       (file.EndsWith(".yaml") && Hash(a.FullName)!=Hash(Join(Build,file))))
                        throw new IOException("复制时方案刚好更新，请重新打开试写版。");
                }
                if(Persistent&&seed){
                    // Publish the initial snapshot only after every source file has been verified.
                    Directory.Move(Home,final);
                    Home=final;Build=Join(Home,"build"); Shared=Join(Home,"shared"); Logs=Join(Home,"logs");
                }
            } catch { Dispose(); throw; }
        }
        static void ClearOwnedTree(string folder) {
            if(Link(folder))return;
            foreach(string dir in Directory.GetDirectories(folder).OrderBy(s=>Path.GetFileName(s)=="logs"))ClearOwnedTree(dir);
            foreach(string fp in Directory.GetFiles(folder))if(!Link(fp))File.Delete(fp);
            Directory.Delete(folder,false);
        }
        public void Dispose() {
            try {
                if(!Persistent&&Home!=null&&String.Equals(Home,Path.GetFullPath(Join(Path.GetTempPath(),Owner)),StringComparison.OrdinalIgnoreCase)
                    && Path.GetFileName(Home)==Owner && Owner.StartsWith("RimeScroll-")
                    && Directory.Exists(Home) && !Link(Home) && File.ReadAllText(Join(Home,".session"))==Owner)
                    ClearOwnedTree(Home);
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
            finally { if(lease!=null){lease.Dispose();lease=null;} }
        }
    }
}
