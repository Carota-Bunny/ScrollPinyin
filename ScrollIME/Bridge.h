#pragma once
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <oleauto.h>
#include <msctf.h>
#include <initguid.h>
#include <inputscope.h>
extern "C" void __cxa_pure_virtual() {__builtin_trap();}

static const GUID TIP={0xc47bd6f6,0xe75b,0x4acc,{0x92,0x66,0xb0,0x86,0xef,0x47,0x23,0x0a}};
static const GUID PROFILE={0x549ab75f,0x2d80,0x4be6,{0x80,0x28,0x48,0x76,0x9c,0x60,0xe9,0x92}};
static const GUID HOST={0xc2a773d9,0xe0ab,0x44c6,{0xb5,0xa5,0xb0,0x7d,0x38,0x5a,0x28,0x11}};
static const GUID IID_ProcessorEx={0x6e4e2102,0xf9cd,0x433d,{0xb4,0x96,0x30,0x3c,0xe0,0x3a,0x65,0x07}};
struct ProcessorEx : public ITfTextInputProcessor {virtual HRESULT STDMETHODCALLTYPE ActivateEx(ITfThreadMgr*,TfClientId,DWORD)=0;};
enum Action {UP=301, DOWN, LEFT, RIGHT, SPACE, ESCAPE, BACK, ENTER, NEXT, PREV, TABKEY, HOMEKEY, ENDKEY, DELKEY, LEAVE, LATIN, CHINESE, SHIFTLEFT, SHIFTRIGHT, CHECK=350};
#define COMHR HRESULT STDMETHODCALLTYPE
template<class T> static void drop(T*& p){T* q=p;p=nullptr;if(q)q->Release();}
static long objects=0;
struct Counted {
    long n=1;
    Counted(){InterlockedIncrement(&objects);}
    ~Counted(){InterlockedDecrement(&objects);}
    static void* operator new(size_t n) noexcept {return HeapAlloc(GetProcessHeap(),HEAP_ZERO_MEMORY,n);}
    static void operator delete(void* p){HeapFree(GetProcessHeap(),0,p);}
};
#define REFCOUNT ULONG STDMETHODCALLTYPE AddRef() override {return InterlockedIncrement(&n);} \
    ULONG STDMETHODCALLTYPE Release() override {long x=InterlockedDecrement(&n);if(!x)delete this;return x;}
static HRESULT exchange(IDispatch* remote,int key,const RECT& caret,IDispatch* back,BSTR* result){
    *result=nullptr;
    if(!remote)return E_UNEXPECTED;
    VARIANTARG a[5]={};
    a[0].vt=back?VT_DISPATCH:VT_EMPTY;a[0].pdispVal=back;
    int values[4]={caret.bottom,caret.top,caret.left,key};
    for(int i=0;i<4;i++){a[i+1].vt=VT_I4;a[i+1].lVal=values[i];}
    DISPPARAMS args={a,nullptr,5,0};
    VARIANT v={};EXCEPINFO err={};UINT bad=0;
    HRESULT hr=remote->Invoke(1,IID_NULL,LOCALE_INVARIANT,DISPATCH_METHOD,&args,&v,&err,&bad);
    if(err.bstrSource)SysFreeString(err.bstrSource);
    if(err.bstrDescription)SysFreeString(err.bstrDescription);
    if(err.bstrHelpFile)SysFreeString(err.bstrHelpFile);
    if(SUCCEEDED(hr)){
        if(v.vt==VT_BSTR && v.bstrVal && SysStringLen(v.bstrVal)>0 && SysStringLen(v.bstrVal)<8192){
            *result=v.bstrVal;v.vt=VT_EMPTY;
        }else hr=E_UNEXPECTED;
    }
    VariantClear(&v);return hr;
}
static bool compartment(ITfContext* c,REFGUID id){
    ITfCompartmentMgr* m=nullptr;ITfCompartment* k=nullptr;
    if(FAILED(c->QueryInterface(IID_ITfCompartmentMgr,(void**)&m)))return false;
    m->GetCompartment(id,&k);drop(m);
    if(!k)return false;
    VARIANT v={};bool flag=SUCCEEDED(k->GetValue(&v)) && v.vt==VT_I4 && v.lVal;
    drop(k);VariantClear(&v);return flag;
}
static bool unavailable(ITfContext* c){
    if(!c)return true;
    TF_STATUS s={};
    if(FAILED(c->GetStatus(&s)) || (s.dwDynamicFlags&TF_SD_READONLY))return true;
    if(compartment(c,GUID_COMPARTMENT_KEYBOARD_DISABLED)||compartment(c,GUID_COMPARTMENT_EMPTYCONTEXT))return true;
    HWND focus=GetFocus();WCHAR cls[64]={};
    if(focus && GetClassNameW(focus,cls,64) && (!lstrcmpiW(cls,L"Edit") || !wcsnicmp(cls,L"RichEdit",8))
           && (GetWindowLongPtrW(focus,GWL_STYLE)&ES_PASSWORD))return true;
    return false;
}
static bool sensitive(ITfContext* c,TfEditCookie ec,ITfRange* r){
    ITfReadOnlyProperty* prop=nullptr;
    if(FAILED(c->GetAppProperty(GUID_PROP_INPUTSCOPE,&prop))||!prop)return false;
    VARIANT v={};bool block=false;
    if(SUCCEEDED(prop->GetValue(ec,r,&v)) && v.vt==VT_UNKNOWN && v.punkVal){
        ITfInputScope* scope=nullptr;
        if(SUCCEEDED(v.punkVal->QueryInterface(IID_ITfInputScope,(void**)&scope))){
            InputScope* a=nullptr;UINT n=0;
            if(SUCCEEDED(scope->GetInputScopes(&a,&n)) && a)for(UINT i=0;i<n;i++){
                int k=(int)a[i];if(k==IS_PASSWORD || k==IS_PRIVATE || (k>=63&&k<=66))block=true;
            }
            CoTaskMemFree(a);drop(scope);
        }
    }
    VariantClear(&v);drop(prop);return block;
}
static void fallbackRect(RECT& caret){
    GUITHREADINFO g={};g.cbSize=sizeof(g);
    if(GetGUIThreadInfo(GetCurrentThreadId(),&g) && g.hwndCaret) {
        caret=g.rcCaret;MapWindowPoints(g.hwndCaret,HWND_DESKTOP,(LPPOINT)&caret,2);return;
    }
    RECT rect={};HWND focus=GetFocus();
    if(focus && GetWindowRect(focus,&rect)){caret={rect.left+20,rect.top+30,rect.left+21,rect.top+50};return;}
    POINT point={};GetCursorPos(&point);caret={point.x,point.y,point.x+1,point.y+20};
}
// No reading of surrounding text. The insertion happens only for confirmed words.
class Edit final : public ITfEditSession,public Counted {
    ITfContext* c;BSTR value;ITfComposition* anchor;
public:
    RECT caret={};
    Edit(ITfContext* pc,const WCHAR* text,ITfComposition* a):c(pc),value(text?SysAllocString(text):nullptr),anchor(a){c->AddRef();if(anchor)anchor->AddRef();}
    ~Edit(){SysFreeString(value);drop(anchor);drop(c);}
    REFCOUNT
    COMHR QueryInterface(REFIID iid,void** out) override{
        if(!out)return E_POINTER;*out=nullptr;
        if(iid!=IID_IUnknown&&iid!=IID_ITfEditSession)return E_NOINTERFACE;
        *out=(ITfEditSession*)this;AddRef();return S_OK;
    }
    COMHR DoEditSession(TfEditCookie ec) override{
        if(unavailable(c))return E_ACCESSDENIED;
        TF_SELECTION sel={};ULONG count=0;
        HRESULT hr=c->GetSelection(ec,TF_DEFAULT_SELECTION,1,&sel,&count);
        if(FAILED(hr) || count!=1 || !sel.range)return E_ACCESSDENIED;
        if(sensitive(c,ec,sel.range)){drop(sel.range);return E_ACCESSDENIED;}
        if(!value){
            ITfContextView* view=nullptr;BOOL clipped=FALSE;
            if(SUCCEEDED(c->GetActiveView(&view))&&view){
                ITfRange* start=nullptr;
                if(anchor&&SUCCEEDED(anchor->GetRange(&start))&&start)start->Collapse(ec,TF_ANCHOR_START);
                hr=view->GetTextExt(ec,start?start:sel.range,&caret,&clipped);
                drop(start);
                drop(view);
            }else hr=E_FAIL;
            if(FAILED(hr)||caret.bottom<=caret.top)fallbackRect(caret);
            drop(sel.range);return S_OK;
        }
        hr=sel.range->SetText(ec,0,value,(LONG)SysStringLen(value));
        if(SUCCEEDED(hr)){
            sel.range->Collapse(ec,TF_ANCHOR_END);
            sel.style.ase=TF_AE_NONE;sel.style.fInterimChar=FALSE;
            c->SetSelection(ec,1,&sel);
        }
        drop(sel.range);
        return hr;
    }
};
static HRESULT edit(ITfContext* c,TfClientId tid,const WCHAR* text,RECT* area,ITfComposition* anchor=nullptr){
    if(!c || (text&&!*text))return E_INVALIDARG;
    Edit* e=new Edit(c,text,anchor);if(!e)return E_OUTOFMEMORY;
    HRESULT done=E_FAIL;
    HRESULT hr=c->RequestEditSession(tid,e,TF_ES_SYNC|(text?TF_ES_READWRITE:TF_ES_READ),&done);
    if(area)*area=e->caret;
    e->Release();
    return FAILED(hr)?hr:done;
}
