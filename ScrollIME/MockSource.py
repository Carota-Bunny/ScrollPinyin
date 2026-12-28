from pathlib import Path
import re,sys
# Build-time test only. Generate the interface stubs against the compiler's headers.
h=Path(sys.argv[1]).read_text(encoding='utf8')
d=Path(sys.argv[2])
methods={
 ("ITfContext","RequestEditSession"):"sessions++;if(refuseLock){*phrSession=TF_E_SYNCHRONOUS;return S_OK;}*phrSession=pes->DoEditSession(14);return S_OK;",
 ("ITfContext","GetSelection"):"*pcFetched=1;pSelection->range=&theRange;return S_OK;",
 ("ITfContext","SetSelection"):"return S_OK;",
 ("ITfContext","GetStatus"):"pdcs->dwDynamicFlags=locked?TF_SD_READONLY:0;pdcs->dwStaticFlags=0;return S_OK;",
 ("ITfDocumentMgr","GetTop"):"*ppic=&theContext;return S_OK;",
 ("ITfThreadMgr","GetFocus"):"*ppdimFocus=&theDoc;return S_OK;",
 ("ITfRange","IsEmpty"):"*pfEmpty=(composing?!pending[0]:!selected);return S_OK;",
 ("ITfRange","GetText"):"if(!composing)return E_FAIL;*pcch=(ULONG)wcslen(pending);if(*pcch>cchMax)*pcch=cchMax;CopyMemory(pchText,pending,*pcch*sizeof(WCHAR));return S_OK;",
 ("ITfRange","SetText"):"if(cch<0||cch>=100)return E_FAIL;auto dst=composing?pending:committed;CopyMemory(dst,pchText,cch*sizeof(WCHAR));dst[cch]=0;return S_OK;",
 ("ITfRange","IsEqualEnd"):"*pfEqual=TRUE;return S_OK;",
 ("ITfComposition","GetRange"):"if(!composing)return E_FAIL;*ppRange=&theRange;return S_OK;",
 ("ITfComposition","EndComposition"):"if(!composing)return E_FAIL;if(pending[0]){lstrcpyW(committed,pending);commits++;}composing=false;pending[0]=0;drop(sink);return S_OK;",
 ("ITfContextComposition","StartComposition"):"*ppComposition=nullptr;if(denied)return S_OK;if(composing||selected)return E_FAIL;composing=true;sink=pSink;sink->AddRef();*ppComposition=&theComposition;return S_OK;",
 ("ITfRange","Collapse"):"return S_OK;",
 ("ITfKeystrokeMgr","AdviseKeyEventSink"):"return S_OK;",
 ("ITfKeystrokeMgr","UnadviseKeyEventSink"):"return S_OK;",
}
out=[r'''#define SCROLL_SIM 1
#include "Bridge.h"
#include <stdio.h>
// Deterministic modifiers for this test DLL only. Do not read the user's key state.
static SHORT virtualKeys[256]={};
static SHORT testKeyState(int code){return code>=0&&code<256?virtualKeys[code]:0;}
#define GetKeyState testKeyState
#include "Tip.cpp"
#undef GetKeyState
static WCHAR committed[100]={},pending[100]={};
static bool locked=false,composing=false,denied=false,selected=false,refuseLock=false;
static int commits=0,sessions=0,swallowedModifiers=0;
static ITfLangBarItemMgr* realBar=nullptr;
static ITfCompositionSink* sink=nullptr;''']
for name,instance in [('ITfRange','theRange'),('ITfComposition','theComposition'),('ITfContextComposition','theFactory'),('ITfContext','theContext'),('ITfDocumentMgr','theDoc'),('ITfKeystrokeMgr','theKeys'),('ITfThreadMgr','theManager')]:
 i=h.index(name+' : public')
 b=re.sub(r'\s+',' ',h[i:h.index('};',i)])
 out.append('struct Mock'+name+':public '+name+'{')
 out.append('ULONG STDMETHODCALLTYPE AddRef() override{return 1;} ULONG STDMETHODCALLTYPE Release() override{return 1;}')
 extra='if(id==IID_ITfKeystrokeMgr){*pp=&theKeys;return S_OK;}' if name=='ITfThreadMgr' else ''
 if name=='ITfThreadMgr':extra+='if(id==IID_ITfLangBarItemMgr && realBar){*pp=realBar;realBar->AddRef();return S_OK;}'
 if name=='ITfContext':extra='if(id==IID_ITfContextComposition){*pp=&theFactory;return S_OK;}'
 out.append('COMHR QueryInterface(REFIID id,void** pp)override{*pp=nullptr;'+extra+'return E_NOINTERFACE;}')
 for ty,method,params in re.findall(r'virtual (.*?) STDMETHODCALLTYPE (\w+)\((.*?)\) = 0;',b):
  out.append('COMHR '+method+'('+params+') override{'+methods.get((name,method),'return E_NOTIMPL;')+'}')
 out.append('} '+instance+';')
out.append(r'''
static int input(Tip* tip,WPARAM v){
    BOOL test=0,hit=0;
    tip->OnTestKeyDown(&theContext,v,0,&test);
    if(!test)return 0;
    tip->OnKeyDown(&theContext,v,0,&hit);
    if(!hit)return 0;
    tip->OnTestKeyUp(&theContext,v,0,&test);
    tip->OnKeyUp(&theContext,v,0,&hit);
    return 1;
}
static void pressShift(Tip* t,int side,int scan,bool repeat=false){
    LPARAM flags=1|(scan<<16)|(repeat?0x40000000:0);
    virtualKeys[VK_SHIFT]=(SHORT)0x8000;
    virtualKeys[scan==0x36||side==VK_RSHIFT?VK_RSHIFT:VK_LSHIFT]=(SHORT)0x8000;
    BOOL test=FALSE,hit=FALSE;
    t->OnTestKeyDown(&theContext,side,flags,&test);
    if(test)t->OnKeyDown(&theContext,side,flags,&hit);
    if(hit)swallowedModifiers++;
}
static void releaseShift(Tip* t,int side,int scan){
    virtualKeys[scan==0x36||side==VK_RSHIFT?VK_RSHIFT:VK_LSHIFT]=0;
    virtualKeys[VK_SHIFT]=virtualKeys[VK_LSHIFT]|virtualKeys[VK_RSHIFT];
    LPARAM flags=(LPARAM)0xc0000001|(scan<<16);
    BOOL test=FALSE,hit=FALSE;
    t->OnTestKeyUp(&theContext,side,flags,&test);
    if(test)t->OnKeyUp(&theContext,side,flags,&hit);
    if(hit)swallowedModifiers++;
}
static bool letterWouldPass(Tip* t){
    BOOL test=FALSE;t->OnTestKeyDown(&theContext,'N',1,&test);return !test;
}
static LangButton* item(){
    ITfLangBarItem* control=nullptr;LangButton* b=nullptr;
    if(realBar&&realBar->GetItem(kInputMode,&control)==S_OK&&control)
        control->QueryInterface(kButtonIID,(void**)&b);
    drop(control);return b;
}
static bool matches(Tip* t,bool en){
    if(letterWouldPass(t)!=en)return false;
    if(!realBar)return true;
    auto b=item();if(!b)return false;
    BSTR word=nullptr;DWORD status=0;
    bool ok=b->GetStatus(&status)==S_OK&&status==0&&b->GetText(&word)==S_OK&&word&&
        !wcscmp(word,en?L"\u82f1":L"\u4e2d");
    SysFreeString(word);drop(b);return ok;
}
static int testShift(Tip* t){
    if(!matches(t,false))return 50;
    int start=sessions;
    refuseLock=true;
    // No broker, no synchronous edit permission and no composition.
    for(int i=0;i<100;i++){
        int vk=i%3==0?VK_SHIFT:i%3==1?VK_LSHIFT:VK_RSHIFT;
        int scan=vk==VK_RSHIFT?54:vk==VK_LSHIFT?42:0;
        pressShift(t,vk,scan);releaseShift(t,vk,scan);
        if(!matches(t,i%2==0))return 51;
    }
    if(realBar){
        auto b=item();if(!b)return 71;
        b->OnClick(2,POINT{},nullptr);
        if(!matches(t,true))return 72;
        t->OnKillThreadFocus();t->OnSetThreadFocus();
        if(!matches(t,true))return 73;
        b->OnClick(1,POINT{},nullptr);if(!matches(t,true))return 74;
        b->OnClick(2,POINT{},nullptr);if(!matches(t,false))return 75;
        drop(b);
        printf("Mode button matched all taps, mouse clicks and refocus on the Windows language bar manager\n");
    }
    if(sessions!=start)return 52;
    pressShift(t,VK_SHIFT,42);releaseShift(t,VK_SHIFT,0);
    if(!letterWouldPass(t))return 53;
    pressShift(t,VK_SHIFT,54);releaseShift(t,VK_SHIFT,54);
    if(letterWouldPass(t))return 54;
    pressShift(t,VK_SHIFT,42);pressShift(t,VK_SHIFT,42,true);releaseShift(t,VK_SHIFT,42);
    if(letterWouldPass(t))return 55;
    pressShift(t,VK_SHIFT,42);pressShift(t,VK_SHIFT,54);
    releaseShift(t,VK_SHIFT,42);releaseShift(t,VK_SHIFT,54);
    if(letterWouldPass(t))return 56;
    pressShift(t,VK_SHIFT,42);t->OnKillThreadFocus();releaseShift(t,VK_SHIFT,42);
    if(letterWouldPass(t))return 57;
    const int modifiers[]={VK_CONTROL,VK_MENU,VK_LWIN,VK_RWIN};
    for(int k:modifiers){
        virtualKeys[k]=(SHORT)0x8000;pressShift(t,VK_SHIFT,54);
        releaseShift(t,VK_SHIFT,54);virtualKeys[k]=0;
        if(letterWouldPass(t))return 58;
    }
    BOOL eat=FALSE;
    pressShift(t,VK_SHIFT,42);t->OnTestKeyDown(&theContext,VK_LEFT,1,&eat);
    releaseShift(t,VK_SHIFT,42);
    if(eat||letterWouldPass(t))return 59;
    pressShift(t,VK_SHIFT,54);t->OnTestKeyDown(&theContext,'A',1,&eat);
    releaseShift(t,VK_SHIFT,54);
    if(letterWouldPass(t))return 60;
    locked=true;pressShift(t,VK_SHIFT,54);releaseShift(t,VK_SHIFT,54);locked=false;
    if(letterWouldPass(t))return 61;
    refuseLock=false;
    printf("100 Shift taps, generic/side VK, lock refusal, chords and focus OK\n");
    return 0;
}
static int test(Tip* tip,IDispatch* bus){
    if(FAILED(tip->ActivateEx(&theManager,7,0)))return 22;
    int shiftTest=testShift(tip);if(shiftTest)return shiftTest;
    tip->attach(bus);
    locked=true;
    if(input(tip,'X'))return 23;
    locked=false;
    if(input(tip,VK_DOWN))return 24;
    const char* p="NIHAO";
    while(*p){if(!input(tip,*p++))return 25;}
    if(committed[0]||!composing||!wcsstr(pending,L"ni")||!wcsstr(pending,L"hao"))return 26;
    if(!input(tip,VK_SPACE)||wcscmp(committed,L"\u4f60\u597d")||composing||pending[0]||commits!=1)return 27;
    p="DFTJISUAN";while(*p){if(!input(tip,*p++))return 28;}
    if(!input(tip,'1')||wcscmp(committed,L"DFT\u8ba1\u7b97"))return 29;
    p="YI";while(*p){if(!input(tip,*p++))return 30;}
    if(!input(tip,VK_DOWN)||!input(tip,VK_DOWN)||!input(tip,'2')||wcslen(committed)!=1)return 31;
    p="HAISHUITIYOU";while(*p){if(!input(tip,*p++))return 32;}
    RECT pos={};
    BSTR out=nullptr;HRESULT hr=exchange(bus,351,pos,nullptr,&out);
    SysFreeString(out);
    if(FAILED(hr)||wcscmp(committed,L"\u6d77\u6c34\u63d0\u94c0"))return 33;
    if(!input(tip,'N'))return 34;
    tip->OnKillThreadFocus();
    if(input(tip,VK_SPACE)||composing||pending[0])return 35;
    if(!input(tip,'N')||!input(tip,'I')||wcscmp(pending,L"ni"))return 36;
    if(!input(tip,VK_BACK)||wcscmp(pending,L"n"))return 37;
    if(!input(tip,VK_ESCAPE)||composing||wcscmp(committed,L"\u6d77\u6c34\u63d0\u94c0"))return 38;
    if(!input(tip,'Y')||!input(tip,'I')||!input(tip,VK_DOWN))return 39;
    if(!input(tip,VK_ESCAPE)||!composing||!input(tip,VK_ESCAPE)||composing)return 40;
    if(!input(tip,'N')||!input(tip,'I')||!input(tip,VK_RETURN)||wcscmp(committed,L"ni"))return 41;
    selected=true;
    if(!input(tip,'N')||composing||!input(tip,VK_ESCAPE)||wcscmp(committed,L"ni"))return 42;
    selected=false;denied=true;
    p="NIHAO";while(*p){if(!input(tip,*p++)||composing)return 43;}
    if(!input(tip,VK_SPACE)||wcscmp(committed,L"\u4f60\u597d"))return 44;
    denied=false;
    if(!input(tip,'N')||!sink)return 45;
    auto old=sink;sink=nullptr;composing=false;pending[0]=0;
    old->OnCompositionTerminated(14,&theComposition);old->Release();
    if(input(tip,VK_SPACE))return 46;
    if(!input(tip,'N'))return 47;
    lstrcpyW(pending,L"external");
    tip->OnKillThreadFocus();
    if(wcscmp(committed,L"external")||composing)return 48;
    if(!input(tip,'N')||!input(tip,VK_BACK)||composing)return 49;
    int row=commits;
    p="NIHAO";while(*p){if(!input(tip,*p++))return 62;}
    if(!input(tip,VK_DOWN))return 63;
    pressShift(tip,VK_SHIFT,54);releaseShift(tip,VK_SHIFT,54);
    if(composing||wcscmp(committed,L"nihao")||commits!=row+1||!matches(tip,true))return 64;
    if(input(tip,'N')||input(tip,'I')||input(tip,VK_SPACE))return 65;
    pressShift(tip,VK_SHIFT,42);releaseShift(tip,VK_SHIFT,42);
    p="NIHAO";while(*p){if(!input(tip,*p++))return 66;}
    if(!input(tip,VK_SPACE)||wcscmp(committed,L"\u4f60\u597d"))return 67;
    pressShift(tip,VK_SHIFT,42);releaseShift(tip,VK_SHIFT,42);
    pressShift(tip,VK_SHIFT,54);
    if(input(tip,'A'))return 68;
    releaseShift(tip,VK_SHIFT,54);
    if(!letterWouldPass(tip))return 69;
    pressShift(tip,VK_RSHIFT,54);releaseShift(tip,VK_RSHIFT,54);
    if(!matches(tip,false)||swallowedModifiers)return 70;
    if(realBar){
        p="NIHAO";while(*p){if(!input(tip,*p++))return 76;}
        auto b=item();if(!b)return 77;
        int last=commits;
        b->OnClick(2,POINT{},nullptr);
        if(composing||wcscmp(committed,L"nihao")||commits!=last+1||!matches(tip,true))return 78;
        b->OnClick(2,POINT{},nullptr);
        if(!matches(tip,false))return 79;
        drop(b);
    }
    if(!input(tip,'P'))return 84;
    pressShift(tip,VK_SHIFT,42);if(!input(tip,'H'))return 85;
    releaseShift(tip,VK_SHIFT,42);
    if(!input(tip,'8')||!input(tip,VK_OEM_PERIOD)||!input(tip,'3')||!composing||
       wcscmp(pending,L"pH8.3")||!input(tip,VK_SPACE)||wcscmp(committed,L"pH 8.3"))return 86;
    p="GAUSSIAN16";while(*p){if(!input(tip,*p++))return 87;}
    if(!input(tip,VK_SPACE)||wcscmp(committed,L"Gaussian 16"))return 88;
    p="PH";while(*p){if(!input(tip,*p++))return 89;}
    if(!input(tip,VK_NUMPAD1)||!input(tip,VK_DECIMAL)||!input(tip,VK_NUMPAD0)||
       !input(tip,VK_SPACE)||wcscmp(committed,L"pH 1.0"))return 90;
    p="NIHAO1";while(*p){if(!input(tip,*p++))return 91;}
    if(wcscmp(committed,L"\u4f60\u597d"))return 92;
    printf("TSF pH8.3, Gaussian16, pH 1.0, keypad, number selection OK\n");
    printf("Shift mid-scroll, raw composition commit, English passthrough, Chinese resume OK\n");
    return 0;
}
extern "C" __declspec(dllexport) int __cdecl Drive(IDispatch* bus){
    // The manager lives only in this test process. Never activate the live TIP.
    ITfThreadMgr* thread=nullptr;
    if(FAILED(CoCreateInstance(CLSID_TF_ThreadMgr,nullptr,CLSCTX_INPROC_SERVER,
       IID_ITfThreadMgr,(void**)&thread)))return 80;
    if(FAILED(thread->QueryInterface(IID_ITfLangBarItemMgr,(void**)&realBar)))return 81;
    auto t=new Tip();if(!t)return 21;
    int rc=test(t,bus);
    auto prior=item();
    t->Deactivate();
    auto left=item();
    if(!rc&&(left||!prior))rc=82;
    if(prior)prior->OnClick(2,POINT{},nullptr);
    drop(left);drop(prior);drop(realBar);drop(thread);
    if(!rc){
        if(FAILED(t->ActivateEx(&theManager,7,0)))rc=83;
        else rc=testShift(t); // unsupported hosts must still switch
        t->Deactivate();
    }
    t->Release();
    return rc;
}
''')
(d/'Mock.cpp').write_text('\n'.join(out),encoding='utf8')
