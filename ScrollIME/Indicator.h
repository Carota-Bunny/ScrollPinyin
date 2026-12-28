#pragma once
#include "Bridge.h"
#include <ctfutb.h>
#include <olectl.h>

// The MinGW headers shipped with Zig 0.14.1 expose ITfLangBarItem, but
// not the button extension or the system input-mode and capability GUIDs.
static const GUID kInputMode={0x2c77a81e,0x41cc,0x4178,{0xa3,0xa7,0x5f,0x8a,0x98,0x75,0x68,0xe6}};
static const GUID kTraySupport={0x25504fb4,0x7bab,0x4bc1,{0x9c,0x69,0xcf,0x81,0x89,0x0f,0x0e,0xf5}};
static const IID kButtonIID={0x28c7f1d0,0xde25,0x11d2,{0xaf,0xdd,0x00,0x10,0x5a,0x27,0x99,0xb5}};
struct LangButton : public ITfLangBarItem {
    virtual COMHR OnClick(int,POINT,const RECT*)=0;
    virtual COMHR InitMenu(void*)=0;
    virtual COMHR OnMenuSelect(UINT)=0;
    virtual COMHR GetIcon(HICON*)=0;
    virtual COMHR GetText(BSTR*)=0;
};
struct ModeTarget { virtual void switchFromTray()=0; };

// Use the taskbar's theme, which can differ from the foreground app's.
static COLORREF modeInk(){
    HIGHCONTRASTW contrast={sizeof(HIGHCONTRASTW)};
    if(SystemParametersInfoW(SPI_GETHIGHCONTRAST,sizeof(contrast),&contrast,0)&&
       (contrast.dwFlags&HCF_HIGHCONTRASTON))return GetSysColor(COLOR_WINDOWTEXT);
    DWORD light=0,size=sizeof(light);
    RegGetValueW(HKEY_CURRENT_USER,L"Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize",
                 L"SystemUsesLightTheme",RRF_RT_REG_DWORD,nullptr,&light,&size);
    return light?RGB(20,20,20):RGB(255,255,255);
}
static HBITMAP modeBitmap(int n,DWORD** pixels){
    BITMAPINFO bi={};
    bi.bmiHeader.biSize=sizeof(BITMAPINFOHEADER);
    bi.bmiHeader.biWidth=n;bi.bmiHeader.biHeight=-n;
    bi.bmiHeader.biPlanes=1;bi.bmiHeader.biBitCount=32;
    return CreateDIBSection(nullptr,&bi,DIB_RGB_COLORS,(void**)pixels,nullptr,0);
}
// TSF owns each returned HICON. Rasterize only when it asks for one.
// Render the glyph at 4x, then center its actual ink rather than its font box.
static HICON modeIcon(bool english,int edge,COLORREF color){
    if(edge<12||edge>128)return nullptr;
    const int scale=4,side=edge*scale,canvas=side*2;
    DWORD *source=nullptr,*image=nullptr;
    HDC dc=CreateCompatibleDC(nullptr);
    HBITMAP large=modeBitmap(canvas,&source),small=modeBitmap(edge,&image);
    HFONT font=CreateFontW(-(side-3),0,0,0,FW_NORMAL,FALSE,FALSE,FALSE,GB2312_CHARSET,
            OUT_DEFAULT_PRECIS,CLIP_DEFAULT_PRECIS,ANTIALIASED_QUALITY,DEFAULT_PITCH,L"Microsoft YaHei UI");
    HICON icon=nullptr;
    if(dc&&source&&image&&font){
        auto bm=SelectObject(dc,large),ft=SelectObject(dc,font);
        ZeroMemory(source,canvas*canvas*4);
        SetTextColor(dc,RGB(255,255,255));SetBkMode(dc,TRANSPARENT);
        TextOutW(dc,side/2,side/4,english?L"\u82f1":L"\u4e2d",1);
        GdiFlush();SelectObject(dc,ft);SelectObject(dc,bm);
        int x0=canvas,y0=canvas,x1=-1,y1=-1;
        for(int y=0;y<canvas;y++)for(int x=0;x<canvas;x++)if(source[y*canvas+x]&0xff){
            if(x<x0)x0=x;if(x>x1)x1=x;if(y<y0)y0=y;if(y>y1)y1=y;
        }
        if(x1>=x0&&y1>=y0){
            // A monochrome AND mask is needed for hosts that also copy the mask.
            int stride=((edge+15)/16)*2;
            BYTE mask[128*16]={};
            int dx=(x0+x1+1-side)/2,dy=(y0+y1+1-side)/2;
            for(int y=0;y<edge;y++)for(int x=0;x<edge;x++){
                int sum=0;
                for(int j=0;j<scale;j++)for(int i=0;i<scale;i++){
                    int xx=dx+x*scale+i,yy=dy+y*scale+j;
                    if((unsigned)xx<(unsigned)canvas&&(unsigned)yy<(unsigned)canvas)
                        sum+=source[yy*canvas+xx]&255;
                }
                DWORD a=(sum+8)/16;
                image[y*edge+x]=(a<<24)|((GetRValue(color)*a/255)<<16)|
                    ((GetGValue(color)*a/255)<<8)|(GetBValue(color)*a/255);
                if(!a)mask[y*stride+x/8]|=(BYTE)(0x80>>(x%8));
            }
            HBITMAP mono=CreateBitmap(edge,edge,1,1,mask);
            if(mono){
                ICONINFO ii={TRUE,0,0,mono,small};icon=CreateIconIndirect(&ii);DeleteObject(mono);
            }
        }
    }
    if(font)DeleteObject(font);if(large)DeleteObject(large);if(small)DeleteObject(small);
    if(dc)DeleteDC(dc);return icon;
}

class ModeButton final : public LangButton,public ITfSource,public Counted {
    ModeTarget* owner;
    ITfLangBarItemSink* sink=nullptr;
    bool latin,visible=true;
    DWORD cookie=0;
    void refresh(DWORD flags){
        auto p=sink;if(!p)return;
        AddRef();p->AddRef();p->OnUpdate(flags);p->Release();Release();
    }
    static HRESULT text(BSTR* out,LPCWSTR s){
        if(!out)return E_POINTER;
        *out=SysAllocString(s);return *out?S_OK:E_OUTOFMEMORY;
    }
public:
    ModeButton(ModeTarget* target,bool english):owner(target),latin(english){}
    ~ModeButton(){drop(sink);}
    REFCOUNT
    void publish(bool english,bool force=false){
        if(latin==english&&!force)return;
        latin=english;
        refresh(0x1|0x2|0x4); // TF_LBI_ICON | TF_LBI_TEXT | TF_LBI_TOOLTIP
    }
    void disconnect(){owner=nullptr;drop(sink);}
    COMHR QueryInterface(REFIID iid,void** out) override{
        if(!out)return E_POINTER;*out=nullptr;
        if(iid==IID_IUnknown||iid==IID_ITfLangBarItem||iid==kButtonIID)*out=(LangButton*)this;
        else if(iid==IID_ITfSource)*out=(ITfSource*)this;
        else return E_NOINTERFACE;
        AddRef();return S_OK;
    }
    COMHR AdviseSink(REFIID iid,IUnknown* p,DWORD* id) override{
        if(!p||!id)return E_INVALIDARG;
        *id=TF_INVALID_COOKIE;
        if(iid!=IID_ITfLangBarItemSink)return CONNECT_E_CANNOTCONNECT;
        if(sink)return CONNECT_E_ADVISELIMIT;
        HRESULT hr=p->QueryInterface(iid,(void**)&sink);
        if(FAILED(hr))return CONNECT_E_CANNOTCONNECT;
        if(++cookie==TF_INVALID_COOKIE)cookie=1;
        *id=cookie;return S_OK;
    }
    COMHR UnadviseSink(DWORD id) override{
        if(!sink||id!=cookie)return CONNECT_E_NOCONNECTION;
        drop(sink);return S_OK;
    }
    COMHR GetInfo(TF_LANGBARITEMINFO* info) override{
        if(!info)return E_POINTER;
        *info={};info->clsidService=TIP;info->guidItem=kInputMode;
        info->dwStyle=0x10000|0x2; // TF_LBI_STYLE_BTN_BUTTON | TF_LBI_STYLE_SHOWNINTRAY
        lstrcpynW(info->szDescription,L"\u5377\u8f74\u62fc\u97f3",32);return S_OK;
    }
    COMHR GetStatus(DWORD* status) override{
        if(!status)return E_POINTER;
        *status=(visible?0:1)|(owner?0:2);return S_OK;
    }
    COMHR Show(BOOL show) override{
        if(visible!=!!show){visible=!!show;refresh(0x10000);}
        return S_OK;
    }
    COMHR GetTooltipString(BSTR* out) override{
        return text(out,latin?L"\u5377\u8f74\u62fc\u97f3 \u00b7 \u82f1\u6587 (Shift)":
                              L"\u5377\u8f74\u62fc\u97f3 \u00b7 \u4e2d\u6587 (Shift)");
    }
    COMHR GetText(BSTR* out) override{return text(out,latin?L"\u82f1":L"\u4e2d");}
    COMHR GetIcon(HICON* out) override{
        if(!out)return E_POINTER;
        int edge=GetSystemMetrics(SM_CXSMICON);
        *out=modeIcon(latin,(edge<12||edge>128)?16:edge,modeInk());
        return *out?S_OK:E_FAIL;
    }
    COMHR OnClick(int click,POINT,const RECT*) override{
        if(click==2&&owner&&visible){AddRef();owner->switchFromTray();Release();}
        return S_OK;
    }
    COMHR InitMenu(void*) override{return E_NOTIMPL;}
    COMHR OnMenuSelect(UINT) override{return E_NOTIMPL;}
};
