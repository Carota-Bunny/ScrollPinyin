// Local Windows TSF integration check. Creates the current thread's item
// manager without calling Activate(), switching IMEs, or writing registration.
// No application windows, live input, global sinks or foreground focus required.
#include "Indicator.h"
#include <stdio.h>

static const GUID expectedMode={0x2c77a81e,0x41cc,0x4178,{0xa3,0xa7,0x5f,0x8a,0x98,0x75,0x68,0xe6}};
static const IID expectedButton={0x28c7f1d0,0xde25,0x11d2,{0xaf,0xdd,0x00,0x10,0x5a,0x27,0x99,0xb5}};

struct TestTarget final : ModeTarget {
    int clicks=0;
    void switchFromTray() override { ++clicks; }
};

struct TestSink final : ITfLangBarItemSink, Counted {
    int events=0;
    DWORD seen=0;
    REFCOUNT
    COMHR QueryInterface(REFIID iid,void** out) override {
        if(!out)return E_POINTER;
        *out=nullptr;
        if(iid!=IID_IUnknown&&iid!=IID_ITfLangBarItemSink)return E_NOINTERFACE;
        *out=static_cast<ITfLangBarItemSink*>(this);
        AddRef();
        return S_OK;
    }
    COMHR OnUpdate(DWORD flags) override {
        seen|=flags;
        events++;
        return S_OK;
    }
};

// Compare relative pixel fingerprints. Font rasterization and DPI can vary.
static DWORD readIcon(ModeButton* button,const char* mode) {
    HICON icon=nullptr;
    if(button->GetIcon(&icon)!=S_OK||!icon)return 0;
    ICONINFO info={};
    DWORD fingerprint=0;
    if(GetIconInfo(icon,&info)){
        BITMAP bm={};
        if(GetObjectW(info.hbmColor,sizeof(bm),&bm)&&bm.bmWidth>0&&bm.bmWidth<=256&&
           bm.bmHeight>0&&bm.bmHeight<=256){
            int count=bm.bmWidth*bm.bmHeight;
            DWORD* pixels=(DWORD*)HeapAlloc(GetProcessHeap(),HEAP_ZERO_MEMORY,count*sizeof(DWORD));
            BITMAPINFO dst={};
            dst.bmiHeader.biSize=sizeof(BITMAPINFOHEADER);
            dst.bmiHeader.biWidth=bm.bmWidth;
            dst.bmiHeader.biHeight=-bm.bmHeight;
            dst.bmiHeader.biPlanes=1;
            dst.bmiHeader.biBitCount=32;
            HDC dc=CreateCompatibleDC(nullptr);
            if(pixels&&dc&&GetDIBits(dc,info.hbmColor,0,bm.bmHeight,pixels,&dst,DIB_RGB_COLORS)==bm.bmHeight){
                int visible=0;
                DWORD hash=2166136261u;
                for(int i=0;i<count;i++){
                    if(pixels[i]>>24)visible++;
                    hash=(hash^pixels[i])*16777619u;
                }
                printf("Mode icon %s %ldx%ld pixels with alpha %d, checksum %08lx\n",
                       mode,bm.bmWidth,bm.bmHeight,visible,hash);
                if(visible>0&&visible<count)fingerprint=hash?hash:1;
            }
            if(dc)DeleteDC(dc);
            if(pixels)HeapFree(GetProcessHeap(),0,pixels);
        }
        if(info.hbmColor)DeleteObject(info.hbmColor);
        if(info.hbmMask)DeleteObject(info.hbmMask);
    }
    DestroyIcon(icon);
    return fingerprint;
}

static bool cycle(ModeButton* b,TestSink* sink) {
    BSTR first=nullptr,second=nullptr;
    bool valid=b->GetTooltipString(&first)==S_OK&&first;
    int initial=sink->events;
    DWORD cn=readIcon(b,"CN");
    b->publish(true);
    DWORD en=readIcon(b,"EN");
    if(b->GetTooltipString(&second)!=S_OK||!first||!second||!wcscmp(first,second))valid=false;
    SysFreeString(first);
    SysFreeString(second);
    b->publish(false);
    DWORD back=readIcon(b,"CN");
    printf("Tooltip changed %d, initial events %d, update flags %08lx\n",
           valid,sink->events-initial,sink->seen);
    if(!cn||!en||cn==en||back!=cn||sink->events-initial!=2||(sink->seen&7)!=7)valid=false;

    HANDLE process=GetCurrentProcess();
    DWORD beforeGdi=GetGuiResources(process,GR_GDIOBJECTS);
    DWORD beforeUsr=GetGuiResources(process,GR_USEROBJECTS);
    int start=sink->events;
    for(int i=0;i<256;i++){
        bool english=!(i&1);
        b->publish(english);
        HICON icon=nullptr;
        BSTR letter=nullptr;
        if(b->GetIcon(&icon)!=S_OK||!icon)valid=false;
        if(b->GetText(&letter)!=S_OK||!letter||wcscmp(letter,english?L"\u82f1":L"\u4e2d"))valid=false;
        if(icon)DestroyIcon(icon);
        SysFreeString(letter);
    }
    int diffGdi=(int)GetGuiResources(process,GR_GDIOBJECTS)-(int)beforeGdi;
    int diffUsr=(int)GetGuiResources(process,GR_USEROBJECTS)-(int)beforeUsr;
    printf("256 toggles, %d events, GDI delta %d, USER delta %d\n",sink->events-start,diffGdi,diffUsr);
    return valid&&sink->events-start==256&&diffGdi<=0&&diffUsr<=0;
}

static bool sameObject(ITfLangBarItem* a,ITfLangBarItem* b) {
    IUnknown *left=nullptr,*right=nullptr;
    bool same=a&&b&&SUCCEEDED(a->QueryInterface(IID_IUnknown,(void**)&left))&&left&&
              SUCCEEDED(b->QueryInterface(IID_IUnknown,(void**)&right))&&left==right;
    drop(left);
    drop(right);
    return same;
}

static bool check(ITfLangBarItemMgr* bar) {
    TestTarget target;
    ModeButton* b=new ModeButton(&target,false);
    if(!b)return false;
    TF_LANGBARITEMINFO info={};
    IUnknown* button=nullptr;
    bool success=b->GetInfo(&info)==S_OK&&info.clsidService==TIP&&info.guidItem==expectedMode&&
                 info.szDescription[0]&&(info.dwStyle&0x10000)&&
                 b->QueryInterface(expectedButton,(void**)&button)==S_OK&&button;
    drop(button);
    ITfLangBarItem* item=nullptr;
    HRESULT before=bar->GetItem(expectedMode,&item);
    if(item||FAILED(before)||!success){
        printf("Invalid mode button or thread already has an item (%08lx)\n",before);
        drop(item);
        b->disconnect();
        drop(b);
        return false;
    }
    HRESULT add=bar->AddItem(b);
    if(add!=S_OK){
        printf("AddItem failed %08lx\n",add);
        b->disconnect();
        drop(b);
        return false;
    }
    HRESULT get=bar->GetItem(expectedMode,&item);
    success=get==S_OK&&sameObject(item,b);
    drop(item);
    TestSink* sink=new TestSink();
    DWORD cookie=TF_INVALID_COOKIE;
    HRESULT advise=sink?bar->AdviseItemSink(sink,&cookie,expectedMode):E_OUTOFMEMORY;
    if(advise==S_OK){
        if(!cycle(b,sink))success=false;
        if(bar->UnadviseItemSink(cookie)!=S_OK)success=false;
    }else success=false;
    drop(sink);

    // Call the interface directly with TF_LBI_CLK_LEFT. No mouse event is sent.
    POINT p={};
    RECT rect={};
    if(b->OnClick(2,p,&rect)!=S_OK||target.clicks!=1)success=false;
    HRESULT remove=bar->RemoveItem(b);
    b->disconnect();
    b->OnClick(2,p,&rect);
    if(target.clicks!=1)success=false;
    drop(b);
    HRESULT after=bar->GetItem(expectedMode,&item);
    if(remove!=S_OK||item||after!=before)success=false;
    drop(item);
    printf("Local TSF AddItem %08lx GetItem %08lx AdviseItemSink %08lx RemoveItem %08lx, clicks %d\n",
           add,get,advise,remove,target.clicks);
    return success;
}

int main() {
    if(FAILED(CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED)))return 1;
    ITfThreadMgr* tm=nullptr;
    ITfLangBarItemMgr* bar=nullptr;
    HRESULT hr=CoCreateInstance(CLSID_TF_ThreadMgr,nullptr,CLSCTX_INPROC_SERVER,
                                IID_ITfThreadMgr,(void**)&tm);
    if(SUCCEEDED(hr))hr=tm->QueryInterface(IID_ITfLangBarItemMgr,(void**)&bar);
    bool ok=SUCCEEDED(hr)&&bar&&check(bar);
    drop(bar);
    drop(tm);
    CoUninitialize();
    printf("Indicator test %u bit %s, objects remaining %ld\n",
           (unsigned)(8*sizeof(void*)),ok?"OK":"FAIL",objects);
    return ok&&objects==0?0:2;
}
