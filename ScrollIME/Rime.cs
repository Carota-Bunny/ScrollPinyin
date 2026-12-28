using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.IO;

namespace ScrollLab {
    internal sealed class Choice {
        public readonly int Index,Native;
        public readonly string Text,Note;
        public Choice(int i,string t,string n,int native=-1){Index=i;Native=native<0?i:native;Text=t;Note=n; }
    }
    // C ABI of librime 1.18.0, x64. The iterator owns its strings until Next/End.
    internal sealed class Engine : IDisposable {
        const string D="rime.dll";
        const CallingConvention C=CallingConvention.Cdecl;
        [StructLayout(LayoutKind.Sequential)] struct Traits {
            public int size; public IntPtr shared,user,name,code,version,app,modules;
            public int severity; public IntPtr log,prebuilt,staging;
        }
        [StructLayout(LayoutKind.Sequential)] struct NativeCandidate {public IntPtr text,note,reserved;}
        [StructLayout(LayoutKind.Sequential)] struct Iterator {public IntPtr menu; public int index;public NativeCandidate item;}
        [StructLayout(LayoutKind.Sequential)] struct Composition {public int length,cursor,start,end; public IntPtr preedit;}
        [StructLayout(LayoutKind.Sequential)] struct Menu {public int size,page,last,hilite,count;public IntPtr items,keys;}
        [StructLayout(LayoutKind.Sequential)] struct Context {public int size;public Composition comp;public Menu menu;public IntPtr preview,labels;}
        [StructLayout(LayoutKind.Sequential)] struct Commit {public int size;public IntPtr text;}
        [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern IntPtr LoadLibraryExW(string path,IntPtr file,uint flags);
        [DllImport(D,CallingConvention=C)]static extern void RimeSetup(ref Traits t);
        [DllImport(D,CallingConvention=C)]static extern void RimeInitialize(ref Traits t);
        [DllImport(D,CallingConvention=C)]static extern void RimeFinalize();
        [DllImport(D,CallingConvention=C)]static extern UIntPtr RimeCreateSession();
        [DllImport(D,CallingConvention=C)]static extern int RimeDestroySession(UIntPtr s);
        [DllImport(D,CallingConvention=C)]static extern int RimeGetCurrentSchema(UIntPtr s,IntPtr dest,UIntPtr n);
        [DllImport(D,CallingConvention=C)]static extern int RimeSelectSchema(UIntPtr s,string name);
        [DllImport(D,CallingConvention=C)]static extern void RimeSetOption(UIntPtr s,string name,int value);
        [DllImport(D,CallingConvention=C)]static extern int RimeProcessKey(UIntPtr s,int key,int mod);
        [DllImport(D,CallingConvention=C)]static extern void RimeClearComposition(UIntPtr s);
        [DllImport(D,CallingConvention=C)]static extern int RimeGetContext(UIntPtr s,ref Context x);
        [DllImport(D,CallingConvention=C)]static extern int RimeFreeContext(ref Context x);
        [DllImport(D,CallingConvention=C)]static extern int RimeGetCommit(UIntPtr s,ref Commit x);
        [DllImport(D,CallingConvention=C)]static extern int RimeFreeCommit(ref Commit x);
        [DllImport(D,CallingConvention=C)]static extern int RimeCandidateListFromIndex(UIntPtr s,ref Iterator it,int start);
        [DllImport(D,CallingConvention=C)]static extern int RimeCandidateListNext(ref Iterator it);
        [DllImport(D,CallingConvention=C)]static extern void RimeCandidateListEnd(ref Iterator it);
        [DllImport(D,CallingConvention=C)]static extern int RimeDeleteCandidate(UIntPtr s,UIntPtr index);
        [DllImport(D,CallingConvention=C)]static extern int RimeSelectCandidate(UIntPtr s,UIntPtr index);
        [DllImport(D,CallingConvention=C)]static extern IntPtr RimeGetUserDataDir();
        [DllImport(D,CallingConvention=C)]static extern IntPtr RimeGetStagingDir();
        [DllImport(D,CallingConvention=C)]static extern IntPtr RimeGetSharedDataDir();

        readonly List<IntPtr> pinned=new List<IntPtr>();
        UIntPtr id=UIntPtr.Zero;
        bool live;
        public readonly Profile Files;
        public List<Choice> List = new List<Choice>();
        public string Preedit="";
        public int PreeditCursor;
        public bool Last,Composing;
        public int Limit=7;
        public int Revisions;
        public string LastCommit="";
        public Action<string> Write=null;
        public bool UserIsPrivate {get;private set;}
        static readonly int CandidateSize=Marshal.SizeOf(typeof(NativeCandidate));
        IntPtr Utf8(string s) {
            byte[] b=Encoding.UTF8.GetBytes(s+"\0");
            IntPtr p=Marshal.AllocHGlobal(b.Length);
            Marshal.Copy(b,0,p,b.Length); pinned.Add(p); return p;
        }
        static string Read(IntPtr p) {
            if(p==IntPtr.Zero)return "";
            int n=0;while(n<65536 && Marshal.ReadByte(p,n)!=0)n++;
            if(n==0)return "";
            byte[] data=new byte[n]; Marshal.Copy(p,data,0,n);return Encoding.UTF8.GetString(data);
        }
        public Engine(bool persistent=false,string testRoot=null) {
            if(IntPtr.Size!=8 || Marshal.SizeOf(typeof(Context))!=88 || Marshal.SizeOf(typeof(Iterator))!=40)
                throw new PlatformNotSupportedException("试写版需要 64 位 Windows。");
            Files=new Profile(persistent,testRoot);
            allowSave=persistent&&testRoot==null;ReloadFavorites();
            try {
                if(LoadLibraryExW(Files.EngineFile,IntPtr.Zero,0x900)==IntPtr.Zero)
                    throw new IOException("未能读取本机 Rime 内核。");
                var t=new Traits {size=Marshal.SizeOf(typeof(Traits))-4,shared=Utf8(Files.Shared),user=Utf8(Files.Home),
                    name=Utf8("ScrollLab"),code=Utf8("ScrollLab"),version=Utf8("1.0.0"),app=Utf8("rime.scrolllab"),
                    severity=2,log=Utf8(""),prebuilt=Utf8(Path.Combine(Files.Shared,"build")),staging=Utf8(Files.Build)};
                RimeSetup(ref t); RimeInitialize(ref t);live=true;
                UserIsPrivate=Read(RimeGetUserDataDir())==Files.Home && Read(RimeGetStagingDir())==Files.Build && Read(RimeGetSharedDataDir())==Files.Shared;
                if(!UserIsPrivate)throw new InvalidOperationException("数据隔离检查未通过，已拒绝启动。");
                id=RimeCreateSession();
                if(id==UIntPtr.Zero)throw new InvalidOperationException("未能启动本地试写会话。");
                if(Schema()!="rime_ice" && (RimeSelectSchema(id,"rime_ice")==0 || Schema()!="rime_ice"))
                    throw new InvalidOperationException("未能打开已复制的雾凇拼音方案。");
                RimeSetOption(id,"ascii_mode",0);
                Refresh();
            } catch {Dispose();throw;}
        }
        public string Schema(){
            var p=Marshal.AllocHGlobal(128);
            try {return RimeGetCurrentSchema(id,p,(UIntPtr)128)==0?"":Read(p);}
            finally{Marshal.FreeHGlobal(p);}
        }
        public void Dispose(){
            if(id!=UIntPtr.Zero){RimeClearComposition(id);RimeDestroySession(id);id=UIntPtr.Zero;}
            if(live){RimeFinalize();live=false;}
            foreach(var p in pinned)Marshal.FreeHGlobal(p);pinned.Clear();
            Files.Dispose();
        }
        void Refresh(){
            Revisions++;
            var co=new Commit{size=Marshal.SizeOf(typeof(Commit))-4};LastCommit="";
            if(RimeGetCommit(id,ref co)!=0) {
                try {LastCommit=Read(co.text);} finally {RimeFreeCommit(ref co);}
            }
            List.Clear();Preedit="";PreeditCursor=0;Last=true;Composing=false;
            var x=new Context {size=Marshal.SizeOf(typeof(Context))-4};
            if(RimeGetContext(id,ref x)!=0) {
                try {
                    Preedit=Read(x.comp.preedit);
                    // librime uses UTF-8 byte offsets, TSF uses UTF-16 character positions.
                    if(x.comp.cursor>=x.comp.length)PreeditCursor=Preedit.Length;
                    else if(x.comp.cursor>0){
                        byte[] bytes=Encoding.UTF8.GetBytes(Preedit);
                        int count=Math.Min(bytes.Length,x.comp.cursor);
                        while(count>0&&count<bytes.Length&&(bytes[count]&192)==128)count--;
                        PreeditCursor=Encoding.UTF8.GetCharCount(bytes,0,count);
                    }
                    Composing=x.comp.length!=0 || x.menu.count>0;
                    if(x.menu.count<0 || x.menu.count>100)throw new InvalidDataException("候选数量异常。");
                    Limit=x.menu.size<=0?7:Math.Min(x.menu.size,7);
                    if(x.menu.page==0) {
                        for(int i=0;i<Math.Min(Limit,x.menu.count);i++){
                            var a=(NativeCandidate)Marshal.PtrToStructure(IntPtr.Add(x.menu.items,i*CandidateSize),typeof(NativeCandidate));
                            List.Add(new Choice(i,Read(a.text),Read(a.note)));
                        }
                        Last=x.menu.last!=0 && List.Count==x.menu.count;
                    } else Last=false;
                } finally {RimeFreeContext(ref x);}
            }
            if(List.Count==0 && !Last) Load(Limit);
            if(LastCommit.Length>0 && Write!=null) Write(LastCommit);
        }
        public void Load(int needed){
            if(Last || List.Count>=needed)return;
            Iterator iter=new Iterator();
            if(RimeCandidateListFromIndex(id,ref iter,List.Count)==0){Last=true;return;}
            try {
                while(List.Count<needed) {
                    if(RimeCandidateListNext(ref iter)==0){Last=true;break;}
                    if(iter.index!=List.Count)throw new InvalidDataException("候选位置与内核不一致。");
                    List.Add(new Choice(iter.index,Read(iter.item.text),Read(iter.item.note)));
                }
            } finally { RimeCandidateListEnd(ref iter); }
        }
        // A short-lived spelling buffer exists only during this composition.
        string head="",term=null;
        int caret;
        public bool IsTerm{get{return term!=null;}}
        void ShowTerm(){
            Revisions++;List.Clear();Last=true;Limit=7;Composing=true;LastCommit="";
            Preedit=term;PreeditCursor=caret;
            string chosen=Terms.Display(term);
            List.Add(new Choice(0,chosen,""));
            if(chosen!=term)List.Add(new Choice(1,term,""));
        }
        public bool TryToken(int key){
            if(key<32||key>126)return false;
            char c=(char)key;
            if(term!=null){
                string next=term.Insert(caret,c.ToString());
                if(!Terms.Valid(next))return false;
                term=next;caret++;ShowTerm();return true;
            }
            if(PreeditCursor!=Preedit.Length||!Terms.Start(head,c))return false;
            RimeClearComposition(id);term=head+c;head="";caret=term.Length;ShowTerm();return true;
        }
        void FinishTerm(string text){
            term=null;head="";caret=0;Refresh();LastCommit=text;
        }
        public bool Select(int absolute){
            if(absolute<0||absolute>=List.Count)return false;
            if(term!=null){FinishTerm(List[absolute].Text);return true;}
            head="";track=false;
            int result=RimeSelectCandidate(id,(UIntPtr)List[absolute].Native);Refresh();return result!=0;
        }
        bool EditTerm(int key) {
            if(key==0xff0d){FinishTerm(term);return true;}
            if(key==0x20){FinishTerm(List[0].Text);return true;}
            if(key==0xff51)caret=Math.Max(0,caret-1);
            else if(key==0xff53)caret=Math.Min(term.Length,caret+1);
            else if(key==0xff50)caret=0;
            else if(key==0xff57)caret=term.Length;
            else if(key==0xff08||key==0xffff){
                int at=key==0xff08?caret-1:caret;
                if(at>=0&&at<term.Length){
                    term=term.Remove(at,1);caret=at;
                    if(term.Length==0){FinishTerm("");return true;}
                    if(caret==term.Length&&System.Text.RegularExpressions.Regex.IsMatch(term,@"^[a-zA-Z]+$")){
                        string letters=term;FinishTerm("");Type(letters);return true;
                    }
                }
            }else if(key>=32&&key<127){
                if(TryToken(key))return true;
                // Resume normal pinyin without swallowing the first following letter.
                string prefix=List[0].Text;FinishTerm("");
                bool ok=Send(key);
                LastCommit=prefix+(!ok&&!Composing?((char)key).ToString():LastCommit);
                return true;
            }
            ShowTerm();return true;
        }
        // Only a deliberate pin is written. Indices for the native session never change.
        readonly Dictionary<string,string> favorites=new Dictionary<string,string>();
        public bool AllowSave {get{return Files.Persistent&&allowSave;}}
        bool allowSave;
        public void ReloadFavorites(){
            if(!AllowSave)return;
            try{
                using(var k=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Prefs.Base+"Pins")){
                    favorites.Clear();if(k==null)return;
                    foreach(var name in k.GetValueNames()){
                        string value=k.GetValue(name) as string;
                        if(name.Length<=24&&!String.IsNullOrEmpty(value)&&value.Length<=128)favorites[name]=value;
                    }
                }
            }catch{}
        }
        public bool CanEdit(int i){
            if(i<0||i>=List.Count||term!=null||!track||head.Length==0||List[i].Text.Length>128)return false;
            for(int j=0;j<head.Length;j++)if(head[j]<'a'||head[j]>'z')return false;
            return true;
        }
        public bool Starred(int i){
            string current;return CanEdit(i)&&favorites.TryGetValue(head,out current)&&List[i].Text==current;
        }
        void ApplyPin(){
            string word;
            if(!CanEdit(0)||!favorites.TryGetValue(head,out word))return;
            for(int count=0;count<8&&!Last&&List.Count<512&&!List.Exists(x=>x.Text==word);count++)
                Load(Math.Min(512,List.Count+64));
            Prioritize(word,0);
        }
        void StorePin(string word){
            if(AllowSave)using(var k=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Prefs.Base+"Pins")){
                if(word==null)k.DeleteValue(head,false);else k.SetValue(head,word);
            }
            if(word==null)favorites.Remove(head);else favorites[head]=word;
        }
        public bool EditChoice(int i,bool forget){
            if(!CanEdit(i))return false;
            Choice item=List[i];bool pinnedHere=Starred(i);
            if(forget){
                if(!UserIsPrivate||RimeDeleteCandidate(id,(UIntPtr)item.Native)==0)return false;
                if(pinnedHere)StorePin(null);
            }else{
                if(!pinnedHere&&item.Native>=512)return false;
                StorePin(pinnedHere?null:item.Text);
            }
            Refresh();
            ApplyPin();
            return true;
        }
        void Prioritize(string text,int index){
            int found=List.FindIndex(c=>c.Text==text);
            if(found<=index)return;
            var word=List[found];List.RemoveAt(found);List.Insert(index,word);
            for(int j=index;j<=found;j++){
                var t=List[j];List[j]=new Choice(j,t.Text,t.Note,t.Native);
            }
        }
        bool track=true;
        public bool Send(int key,int mask=0) {
            if(term!=null)return EditTerm(key);
            if(!Composing){track=true;head="";}
            bool ok=RimeProcessKey(id,key,mask)!=0;Refresh();
            if(!Composing||LastCommit.Length>0){head="";track=!Composing;}
            else if(track){
                if(((key>=65&&key<=90)||(key>=97&&key<=122))&&head.Length<24)head+=(char)key;
                else if(key==0xff08&&head.Length>0)head=head.Substring(0,head.Length-1);
                else {head="";track=false;}
            }
            ApplyPin();
            return ok || LastCommit.Length>0;
        }
        public void Clear(){
            term=null;head="";track=true;
            RimeClearComposition(id);Refresh();
        }
        public void Type(string s){foreach(char c in s)Send(c);}
    }
}
