#include "Bridge.h"
#include "Inline.h"
#include "Indicator.h"
class Tip;
class Click final: public IDispatch, public Counted {
public:
    Tip* owner;
    explicit Click(Tip* p):owner(p){}
    REFCOUNT
    COMHR QueryInterface(REFIID iid,void** out) override{
        if(!out)return E_POINTER;*out=nullptr;
        if(iid!=IID_IUnknown && iid!=IID_IDispatch)return E_NOINTERFACE;
        *out=(IDispatch*)this;AddRef();return S_OK;
    }
    COMHR GetTypeInfoCount(UINT* nfo) override{if(nfo)*nfo=0;return S_OK;}
    COMHR GetTypeInfo(UINT,LCID,ITypeInfo**) override{return DISP_E_BADINDEX;}
    COMHR GetIDsOfNames(REFIID,LPOLESTR* names,UINT count,LCID,DISPID* ids) override{
        if(count!=1 || !names || !ids || lstrcmpiW(names[0],L"Accept"))return DISP_E_UNKNOWNNAME;
        ids[0]=1;return S_OK;
    }
    COMHR Invoke(DISPID,REFIID,LCID,WORD,DISPPARAMS*,VARIANT*,EXCEPINFO*,UINT*) override;
};
static bool held(int key){return !!(GetKeyState(key)&0x8000);}
static bool shortcut(){return held(VK_CONTROL)||held(VK_MENU)||held(VK_LWIN)||held(VK_RWIN);}
// Some editors send VK_SHIFT with no scan code, others report a side-specific VK.
// Both sides use the same gesture. Never toggle on a test callback or on auto-repeat.
static unsigned shiftSide(WPARAM v,LPARAM l){
    if(v==VK_LSHIFT)return 1;
    if(v==VK_RSHIFT)return 2;
    if(v!=VK_SHIFT)return 0;
    unsigned scan=(unsigned)((l>>16)&255);
    return scan==0x2a?1:scan==0x36?2:3;
}
struct ShiftTap {
    unsigned side=0;
    bool single=false;
    ULONGLONG start=0;
    void reset(){side=0;single=false;start=0;}
    void chord(){single=false;}
    void press(unsigned which,LPARAM flags){
        bool repeat=(flags&0x40000000)!=0;
        if(!side){
            side=which;single=!repeat;start=GetTickCount64();
        }else if(!(side&which)||repeat)single=false;
        if(held(VK_LSHIFT)&&held(VK_RSHIFT))single=false;
    }
    bool release(unsigned which){
        bool tap=(side&which)&&single&&GetTickCount64()-start<900;
        reset();
        return tap;
    }
};
static int mapKey(WPARAM v,bool composing,bool shift,bool english){
    if(english)return 0;
    if(v>='A' && v<='Z')return (int)v+(shift?0:32);
    if(v>='0'&&v<='9'){
        if(shift)return ")!@#$%^&*("[v-'0'];
        return composing?(int)v:0;
    }
    if(v>=VK_NUMPAD0 && v<=VK_NUMPAD9)return composing?(int)(v-VK_NUMPAD0)+'0':0;
    switch(v){
        case VK_OEM_COMMA:return shift?'<':',';
        case VK_OEM_PERIOD:return shift?'>':'.';
        case VK_OEM_1:return shift?':':';';
        case VK_OEM_2:return shift?'?':'/';
        case VK_OEM_3:return shift?'~':96;
        case VK_OEM_4:return shift?'{':'[';
        case VK_OEM_5:return shift?'|':'\\';
        case VK_OEM_6:return shift?'}':']';
        case VK_OEM_7:return shift?'"':'\'';
        case VK_OEM_MINUS:return composing&&!shift?320:(shift?'_':'-');
        case VK_OEM_PLUS:return composing&&!shift?321:(shift?'+':'=');
    }
    if(!composing)return 0;
    if(v==VK_DECIMAL)return '.';
    if(v==VK_SUBTRACT)return 320;
    if(v==VK_ADD)return '+';
    if(v==VK_DIVIDE)return '/';
    switch(v){
        case VK_DOWN:return DOWN;case VK_UP:return UP;
        case VK_LEFT:return shift?SHIFTLEFT:LEFT;case VK_RIGHT:return shift?SHIFTRIGHT:RIGHT;
        case VK_SPACE:return SPACE;case VK_ESCAPE:return ESCAPE;
        case VK_BACK:return BACK;case VK_RETURN:return ENTER;
        case VK_NEXT:return NEXT;case VK_PRIOR:return PREV;
        case VK_TAB:return TABKEY;case VK_HOME:return HOMEKEY;
        case VK_END:return ENDKEY;case VK_DELETE:return DELKEY;
        default:return 0;
    }
}
static bool protectedProcess(){
    HANDLE token=nullptr;TOKEN_ELEVATION elev={};DWORD len=0;
    if(!OpenProcessToken(GetCurrentProcess(),TOKEN_QUERY,&token))return true;
    BOOL ok=GetTokenInformation(token,TokenElevation,&elev,sizeof(elev),&len);
    DWORD container=0;GetTokenInformation(token,TokenIsAppContainer,&container,sizeof(container),&len);
    CloseHandle(token);return !ok || elev.TokenIsElevated || container;
}
static HRESULT subscribe(IUnknown* from,REFIID id,IUnknown* to,DWORD* cookie){
    ITfSource* s=nullptr;
    HRESULT hr=from->QueryInterface(IID_ITfSource,(void**)&s);
    if(SUCCEEDED(hr)){hr=s->AdviseSink(id,to,cookie);drop(s);}return hr;
}
static void detach(IUnknown* from,DWORD& cookie){
    if(!from||cookie==TF_INVALID_COOKIE)return;
    DWORD old=cookie;cookie=TF_INVALID_COOKIE;
    ITfSource* s=nullptr;
    if(SUCCEEDED(from->QueryInterface(IID_ITfSource,(void**)&s))){s->UnadviseSink(old);drop(s);}
}
#include "Modes.h"
class Tip final:public ProcessorEx,public ITfKeyEventSink,public ITfThreadMgrEventSink,public ITfThreadFocusSink,public ITfTextEditSink,public Counted,public ModeTarget {
    ITfThreadMgr* tm=nullptr; ITfKeystrokeMgr* keys=nullptr; ITfContext* active=nullptr;
    DWORD docCookie=TF_INVALID_COOKIE,focusCookie=TF_INVALID_COOKIE,editCookie=TF_INVALID_COOKIE;
    TfClientId tid=0;
    IDispatch* port=nullptr;Click* cb=nullptr;
    Inline* writing=nullptr;
    bool listening=false,restricted=false,latin=false,busy=false;
    ShiftTap shift;
    ITfLangBarItemMgr* bar=nullptr;
    ModeButton* indicator=nullptr;
    bool changing=false,installing=false;
    void hideIndicator(){
        auto old=indicator;auto mgr=bar;indicator=nullptr;bar=nullptr;
        if(old){
            if(mgr)mgr->RemoveItem(old);
            old->disconnect();old->Release();
        }
        drop(mgr);
    }
    void showIndicator(){
        if(!tm||!listening||restricted||installing||indicator)return;
        installing=true;
        ITfLangBarItemMgr* mgr=nullptr;
        if(SUCCEEDED(tm->QueryInterface(IID_ITfLangBarItemMgr,(void**)&mgr))&&mgr){
            auto button=new ModeButton(this,latin);
            if(button){
                HRESULT hr=mgr->AddItem(button);
                if(SUCCEEDED(hr)&&listening&&tm){
                    indicator=button;bar=mgr;mgr=nullptr;
                    button->Show(TRUE);
                }else{
                    if(SUCCEEDED(hr))mgr->RemoveItem(button);
                    button->disconnect();drop(button);
                }
            }
            drop(mgr);
        }
        installing=false;
    }
    AppMode language;
    void switchMode(ITfContext* c){
        if(changing||!tm||!listening||busy||restricted)return;
        changing=true;
        // Keep idle taps independent of the editor's lock and the Rime host.
        if((!active||(active==c&&key(c,latin?CHINESE:LATIN)))&&tm&&listening){
            latin=!latin;
            language.save(latin);
            if(indicator)indicator->publish(latin);
            else showIndicator();
        }
        changing=false;
    }
    bool eaten[256]={};ULONGLONG cooldown=0;
    void forget(){
        if(cb)cb->owner=nullptr;
        auto pending=writing;writing=nullptr;
        if(pending)pending->owner=nullptr;
        drop(cb);detach(active,editCookie);drop(active);
        if(pending){
            if(pending->part)pending->request(nullptr,true);
            pending->Release();
        }
    }
    void stop(bool disconnect=false){
        shift.reset();
        bool notify=active!=nullptr;
        forget();
        if(port && notify && !busy){
            busy=true;BSTR b=nullptr;RECT r={};
            exchange(port,LEAVE,r,nullptr,&b);SysFreeString(b);busy=false;
        }
        if(disconnect)drop(port);
    }
    bool current(ITfContext* c){
        ITfDocumentMgr* doc=nullptr;ITfContext* top=nullptr;
        if(!tm||!c||FAILED(tm->GetFocus(&doc))||!doc)return false;
        doc->GetTop(&top);bool yes=(top==c);drop(top);drop(doc);return yes;
    }
    bool ensure(){
        if(port)return true;
        if(GetTickCount64()<cooldown)return false;
        HRESULT hr=CoCreateInstance(HOST,nullptr,CLSCTX_LOCAL_SERVER,IID_IDispatch,(void**)&port);
        if(FAILED(hr)){cooldown=GetTickCount64()+4000;return false;}
        return true;
    }
    bool update(ITfContext* c,BSTR message){
        if(!writing&&message[0]==L'D')
            return !message[1]||edit(c,tid,message+1,nullptr)==S_OK;
        if(!writing)writing=new Inline(this,c,tid);
        if(!writing)return false;
        Inline* op=writing;op->AddRef();
        HRESULT hr=op->request(message);
        bool ok=SUCCEEDED(hr)&&op==writing;
        op->Release();return ok;
    }
    bool key(ITfContext* c,int k){
        if(!k||!c||busy||!tm || restricted || unavailable(c))return false;
        if(active && active!=c)stop();
        busy=true;
        RECT caret={};
        bool finishCode=(k==LATIN||k==CHINESE)&&active==c&&writing;
        if((!finishCode&&edit(c,tid,nullptr,&caret,writing?writing->part:nullptr)!=S_OK) || !ensure() || !tm){busy=false;stop();return false;}
        if(!cb)cb=new Click(this);
        if(!cb){busy=false;return false;}
        BSTR b=nullptr;
        HRESULT hr=exchange(port,k,caret,active?nullptr:cb,&b);
        bool ok=SUCCEEDED(hr)&&b&&tm&&current(c) && (b[0]==L'C'||b[0]==L'D');
        if(ok)ok=update(c,b);
        if(ok && b[0]==L'C'){
            if(!active){active=c;c->AddRef();subscribe(c,IID_ITfTextEditSink,(ITfTextEditSink*)this,&editCookie);}
        }else {
            forget();
            if(FAILED(hr))drop(port);
            else if(b && b[0]==L'C' && port){
                BSTR discard=nullptr;exchange(port,LEAVE,caret,nullptr,&discard);SysFreeString(discard);
            }
        }
        SysFreeString(b);busy=false;
        return ok;
    }
public:
    REFCOUNT
#ifdef SCROLL_SIM
    void attach(IDispatch* bus){port=bus;port->AddRef();}
#endif
    ~Tip(){listening=false;hideIndicator();forget();drop(port);drop(keys);drop(tm);}
    void switchFromTray() override{
        if(!tm||!listening||busy||restricted||changing)return;
        AddRef();
        shift.reset();
        // A delayed click must never write to a stale application's document.
        auto c=active;
        if(c)c->AddRef();
        if(!c||(current(c)&&c==active&&!unavailable(c)))switchMode(c);
        drop(c);
        Release();
    }
    void terminated(Inline* sender){if(writing==sender)stop();}
    COMHR QueryInterface(REFIID iid,void** pp) override{
        if(!pp)return E_POINTER;
        *pp=nullptr;
        if(iid==IID_IUnknown||iid==IID_ITfTextInputProcessor||iid==IID_ProcessorEx)*pp=(ProcessorEx*)this;
        else if(iid==IID_ITfKeyEventSink)*pp=(ITfKeyEventSink*)this;
        else if(iid==IID_ITfThreadMgrEventSink)*pp=(ITfThreadMgrEventSink*)this;
        else if(iid==IID_ITfThreadFocusSink)*pp=(ITfThreadFocusSink*)this;
        else if(iid==IID_ITfTextEditSink)*pp=(ITfTextEditSink*)this;
        else return E_NOINTERFACE;
        AddRef();return S_OK;
    }
    COMHR Activate(ITfThreadMgr* mgr,TfClientId client) override{
        DWORD flags=0;ITfThreadMgrEx* ext=nullptr;
        if(mgr && SUCCEEDED(mgr->QueryInterface(IID_ITfThreadMgrEx,(void**)&ext))){ext->GetActiveFlags(&flags);drop(ext);}
        return ActivateEx(mgr,client,flags);
    }
    COMHR ActivateEx(ITfThreadMgr* mgr,TfClientId client,DWORD flags) override{
        if(!mgr || tm)return E_INVALIDARG;
        tm=mgr;tm->AddRef();tid=client;
        restricted=protectedProcess()||!!(flags&(TF_TMF_SECUREMODE|TF_TMF_UIELEMENTENABLEDONLY));
        if(restricted)return S_OK;
        latin=language.restore(false,true);
        HRESULT hr=tm->QueryInterface(IID_ITfKeystrokeMgr,(void**)&keys);
        if(SUCCEEDED(hr))hr=keys->AdviseKeyEventSink(tid,(ITfKeyEventSink*)this,TRUE);
        if(FAILED(hr)){drop(keys);drop(tm);return hr;}
        listening=true;
        subscribe(tm,IID_ITfThreadMgrEventSink,(ITfThreadMgrEventSink*)this,&docCookie);
        subscribe(tm,IID_ITfThreadFocusSink,(ITfThreadFocusSink*)this,&focusCookie);
        showIndicator();
        return S_OK;
    }
    COMHR Deactivate() override{
        bool advised=listening;listening=false;
        hideIndicator();
        stop(true);detach(tm,focusCookie);detach(tm,docCookie);
        if(keys&&advised)keys->UnadviseKeyEventSink(tid);
        listening=false;drop(keys);drop(tm);tid=0;
        ZeroMemory(eaten,sizeof eaten);return S_OK;
    }
    COMHR OnSetFocus(BOOL foreground) override{if(!foreground)stop();return S_OK;}
    COMHR OnSetThreadFocus() override{
        if(listening&&!active&&!restricted&&!busy)latin=language.restore(latin,false);
        if(indicator)indicator->publish(latin,true);
        else showIndicator();
        return S_OK;
    }
    COMHR OnKillThreadFocus() override{stop();return S_OK;}
    COMHR OnInitDocumentMgr(ITfDocumentMgr*) override{return S_OK;}
    COMHR OnUninitDocumentMgr(ITfDocumentMgr*) override{return S_OK;}
    COMHR OnSetFocus(ITfDocumentMgr* d,ITfDocumentMgr* old) override{if(d!=old)stop();return S_OK;}
    COMHR OnPushContext(ITfContext* c) override{if(active!=c)stop();return S_OK;}
    COMHR OnPopContext(ITfContext* c) override{if(active==c)stop();return S_OK;}
    COMHR OnEndEdit(ITfContext* c,TfEditCookie ec,ITfEditRecord* record) override{
        BOOL changed=false;
        if(!busy && c==active && record && SUCCEEDED(record->GetSelectionStatus(&changed)) && changed &&
           (!writing||!writing->atCaret(ec)))stop();
        return S_OK;
    }
    COMHR OnTestKeyDown(ITfContext* c,WPARAM v,LPARAM l,BOOL* eat) override{
        if(!eat)return E_POINTER;*eat=FALSE;
        if(!tm||busy||restricted||v>=256)return S_OK;
        if(active && active!=c)stop();
        unsigned side=shiftSide(v,l);
        if(!side)shift.chord();
        if(shortcut() || (GetKeyState(VK_CAPITAL)&1) || v==VK_CAPITAL || unavailable(c)){
            shift.chord();
            if(active)stop();return S_OK;
        }
        if(side){shift.press(side,l);*eat=TRUE;return S_OK;}
        *eat=mapKey(v,active,held(VK_SHIFT),latin)!=0;
        return S_OK;
    }
    COMHR OnTestKeyUp(ITfContext*,WPARAM v,LPARAM l,BOOL* eat) override{
        if(!eat)return E_POINTER;
        *eat=(v<256 && eaten[v]) || (shiftSide(v,l)&&shift.side);
        return S_OK;
    }
    COMHR OnKeyDown(ITfContext* c,WPARAM v,LPARAM l,BOOL* eat) override{
        if(!eat)return E_POINTER;*eat=FALSE;
        if(v>=256||!tm||restricted||busy)return S_OK;
        unsigned side=shiftSide(v,l);
        if(!side)shift.chord();
        if(shortcut()||(GetKeyState(VK_CAPITAL)&1)||v==VK_CAPITAL||unavailable(c)){
            shift.chord();return S_OK;
        }
        // Observe both halves of a tap, but let the application see the modifier
        // itself. Editors may rely on the raw down/up pair for selection shortcuts.
        if(side){shift.press(side,l);return S_OK;}
        bool ok=key(c,mapKey(v,active,held(VK_SHIFT),latin));
        eaten[v]=ok;*eat=ok;return S_OK;
    }
    COMHR OnKeyUp(ITfContext* c,WPARAM v,LPARAM l,BOOL* eat) override{
        if(!eat)return E_POINTER;
        *eat=v<256 && eaten[v];if(v<256)eaten[v]=false;
        unsigned side=shiftSide(v,l);
        if(side&&shift.side){
            *eat=FALSE;
            if(!shift.release(side)||!tm||restricted||busy||shortcut()||
               (GetKeyState(VK_CAPITAL)&1)||unavailable(c))return S_OK;
            switchMode(c);
        }
        return S_OK;
    }
    COMHR OnPreservedKey(ITfContext*,REFGUID,BOOL* eat) override{if(eat)*eat=FALSE;return S_OK;}
    bool accept(Click* sender,BSTR b){
        if(!tm || !active || !b || cb!=sender||busy||!current(active)||unavailable(active))return false;
        if(SysStringLen(b)>8191 || (*b!=L'C'&&*b!=L'D'))return false;
        busy=true;
        bool ok=update(active,b);
        if(!ok||b[0]==L'D')forget();
        busy=false;return ok;
    }
};
COMHR Inline::OnCompositionTerminated(TfEditCookie,ITfComposition* c){
    if(c&&part==c){
        AddRef();terminated=true;drop(part);remember(nullptr);
        Tip* p=owner;
        if(p){p->AddRef();p->terminated(this);p->Release();}
        Release();
    }
    return S_OK;
}
COMHR Click::Invoke(DISPID id,REFIID,LCID,WORD,DISPPARAMS* args,VARIANT* result,EXCEPINFO*,UINT*){
    if(id!=1||!args||args->cArgs!=1||args->rgvarg[0].vt!=VT_BSTR)return DISP_E_BADPARAMCOUNT;
    Tip* p=owner;if(!p)return E_ABORT;
    AddRef();p->AddRef();bool ok=p->accept(this,args->rgvarg[0].bstrVal);
    if(result){VariantInit(result);result->vt=VT_BOOL;result->boolVal=ok?VARIANT_TRUE:VARIANT_FALSE;}
    p->Release();Release();return ok?S_OK:E_ABORT;
}
class Factory final:public IClassFactory,public Counted {
public:
    REFCOUNT
    COMHR QueryInterface(REFIID i,void** out) override{
        if(!out)return E_POINTER;*out=nullptr;
        if(i!=IID_IUnknown&&i!=IID_IClassFactory)return E_NOINTERFACE;
        *out=(IClassFactory*)this;AddRef();return S_OK;
    }
    COMHR LockServer(BOOL lock) override{if(lock)InterlockedIncrement(&objects);else InterlockedDecrement(&objects);return S_OK;}
    COMHR CreateInstance(IUnknown* outer,REFIID i,void** out) override{
        if(!out)return E_POINTER;*out=nullptr;if(outer)return CLASS_E_NOAGGREGATION;
        Tip* t=new Tip();if(!t)return E_OUTOFMEMORY;
        HRESULT hr=t->QueryInterface(i,out);t->Release();return hr;
    }
};
#define EXPORT extern "C" __declspec(dllexport) HRESULT __stdcall
EXPORT DllGetClassObject(REFCLSID cls,REFIID iid,void** ptr){
    if(cls!=TIP)return CLASS_E_CLASSNOTAVAILABLE;
    Factory* f=new Factory();if(!f)return E_OUTOFMEMORY;
    HRESULT hr=f->QueryInterface(iid,ptr);f->Release();return hr;
}
EXPORT DllCanUnloadNow(){return objects==0?S_OK:S_FALSE;}
#include "Registration.inc"
