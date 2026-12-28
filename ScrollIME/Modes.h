#pragma once
// Per-application language only. Never retain a path, document or a typed character.
static const WCHAR* prefsKey=L"Software\\ScrollPinyin\\Options";
static const WCHAR* memoryKey=L"Software\\ScrollPinyin\\Modes";
static DWORD readValue(LPCWSTR key,LPCWSTR name,DWORD fallback){
#if defined(SCROLL_SIM)
    return fallback;
#else
    DWORD v=0,cb=sizeof v;
    return RegGetValueW(HKEY_CURRENT_USER,key,name,RRF_RT_REG_DWORD,nullptr,&v,&cb)==ERROR_SUCCESS?v:fallback;
#endif
}
static int ruleFor(WCHAR* block,LPCWSTR exe){
    bool section=false,match=false;
    WCHAR* next=nullptr;
    for(WCHAR* line=block;line;line=next){
        next=wcschr(line,L'\n');if(next)*next++=0;
        int len=lstrlenW(line);
        while(len>0&&(line[len-1]==L'\r'||line[len-1]==L' '))line[--len]=0;
        if(!len||line[0]==L'#')continue;
        if(*line!=L' '){if(section)break;section=!lstrcmpW(line,L"app_options:");continue;}
        if(!section||len<=3||line[1]!=L' ')continue;
        if(line[2]!=L' '){
            match=false;if(line[len-1]!=L':')continue;
            WCHAR* text=line+2;line[--len]=0;
            if(len>4&&(*text==L'"'||*text==L'\'')&&line[len-1]==*text){line[len-1]=0;++text;}
            match=!lstrcmpiW(text,exe);
        }else if(match){
            if(!lstrcmpW(line,L"    ascii_mode: true"))return 1;
            if(!lstrcmpW(line,L"    ascii_mode: false"))return 0;
        }
    }
    return -1;
}
static int weaselMode(LPCWSTR name){
    WCHAR path[1024]={};DWORD n=GetEnvironmentVariableW(L"APPDATA",path,990);
    if(!n||n>=990||!name[0])return -1;
    lstrcatW(path,L"\\Rime\\build\\weasel.yaml");
    HANDLE f=CreateFileW(path,GENERIC_READ,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,nullptr,
       OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL|FILE_FLAG_OPEN_REPARSE_POINT,nullptr);
    if(f==INVALID_HANDLE_VALUE)return -1;
    BY_HANDLE_FILE_INFORMATION stat={};int result=-1;
    if(GetFileInformationByHandle(f,&stat)&&!(stat.dwFileAttributes&FILE_ATTRIBUTE_REPARSE_POINT)&&
       !stat.nFileSizeHigh&&stat.nFileSizeLow>0&&stat.nFileSizeLow<524288){
        DWORD size=stat.nFileSizeLow,got=0;
        char* bytes=(char*)HeapAlloc(GetProcessHeap(),0,size);
        WCHAR* text=(WCHAR*)HeapAlloc(GetProcessHeap(),HEAP_ZERO_MEMORY,(size+2)*sizeof(WCHAR));
        if(bytes&&text&&ReadFile(f,bytes,size,&got,nullptr)&&got==size&&
           MultiByteToWideChar(CP_UTF8,MB_ERR_INVALID_CHARS,bytes,(int)size,text,(int)size)>0)
            result=ruleFor(text+(text[0]==0xfeff?1:0),name);
        if(bytes)HeapFree(GetProcessHeap(),0,bytes);
        if(text)HeapFree(GetProcessHeap(),0,text);
    }
    CloseHandle(f);return result;
}
struct AppMode {
    WCHAR name[260]={};int rule=-1;DWORD mode=1,revision=0;
    static bool enabled(int r,DWORD policy){return policy==2||(policy==1&&r<0);}
    static bool choose(int r,DWORD policy,DWORD last){
        return enabled(r,policy)&&last<=1?last!=0:r==1;
    }
    bool restore(bool previous,bool initial){
        DWORD m=readValue(prefsKey,L"Memory",1),rev=readValue(prefsKey,L"Revision",0);
        bool reset=initial||m!=mode||rev!=revision;
        mode=m;revision=rev;
        if(initial){
            WCHAR fn[1024]={};DWORD n=GetModuleFileNameW(nullptr,fn,1024);
            if(n&&n<1024){
                const WCHAR* p=wcsrchr(fn,L'\\');p=p?p+1:fn;
                if(lstrlenW(p)<260)lstrcpyW(name,p);
            }
        }
        if(reset)rule=weaselMode(name);
        DWORD saved=enabled(rule,m)&&name[0]?readValue(memoryKey,name,2):2;
        if(!reset&&saved>1)return previous;
        return choose(rule,m,saved);
    }
    void save(bool english){
#if !defined(SCROLL_SIM)
        if(!name[0]||!enabled(rule,readValue(prefsKey,L"Memory",1)))return;
        DWORD v=english?1:0;
        RegSetKeyValueW(HKEY_CURRENT_USER,memoryKey,name,REG_DWORD,&v,sizeof(v));
#endif
    }
};
