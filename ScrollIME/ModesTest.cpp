#include <windows.h>
#include <stdio.h>
// Redirect only the value reads/writes of this test binary into process memory.
static DWORD remembered=2,policy=1,rev=0;
static WCHAR own[260]={};
static LONG testGet(HKEY,LPCWSTR,LPCWSTR name,DWORD,DWORD*,void* data,DWORD*){
    DWORD v;
    if(!lstrcmpW(name,L"Memory"))v=policy;
    else if(!lstrcmpW(name,L"Revision"))v=rev;
    else if(!lstrcmpiW(name,own)&&remembered<2)v=remembered;
    else return ERROR_FILE_NOT_FOUND;
    *(DWORD*)data=v;return ERROR_SUCCESS;
}
static LONG testSet(HKEY,LPCWSTR,LPCWSTR name,DWORD,const void* data,DWORD){
    lstrcpyW(own,name);remembered=*(const DWORD*)data;return ERROR_SUCCESS;
}
#define RegGetValueW testGet
#define RegSetKeyValueW testSet
#include "Modes.h"
static int fixture(LPCWSTR app){
    WCHAR input[]=L"app_options:\n  editor.exe:\n    ascii_mode: false\n  console.exe:\n    ascii_mode: true\n";
    return ruleFor(input,app);
}
int main(){
    SetEnvironmentVariableW(L"APPDATA",nullptr);
    if(fixture(L"EDITOR.EXE")!=0||fixture(L"console.exe")!=1||fixture(L"unknown.exe")!=-1)return 2;
    for(int rule=-1;rule<=1;rule++)for(int policy=0;policy<=2;policy++)for(int last=0;last<=2;last++){
       bool actual=AppMode::choose(rule,policy,last);
       bool want=(rule==1);
       if(last<2&&(policy==2||(rule<0&&policy==1)))want=last==1;
       if(want!=actual)return 3;
    }
    AppMode a;
    if(a.restore(false,true))return 4;
    a.save(true);
    AppMode reopened;
    if(!reopened.restore(false,true))return 5;
    remembered=2;rev++;
    if(reopened.restore(true,false))return 6;
    reopened.rule=0;reopened.save(true);
    if(remembered!=2)return 7;
    policy=2;reopened.save(true);
    if(remembered!=1||!reopened.restore(false,false))return 8;
    policy=0;
    if(reopened.restore(true,false))return 9;
    puts("Memory restart, forget, fixed mode, all and off OK");
    puts("Passed 27 combinations and 3 isolated app rules");
    return 0;
}
