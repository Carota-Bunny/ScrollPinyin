#pragma once
// The TSF range is the only temporary text owned by this service. Never synthesize
// backspaces, and never substitute a new selection for a lost composition.
class Tip;
class Inline;
class WriteSession final:public ITfEditSession,public Counted {
    Inline* state;BSTR message;
public:
    WriteSession(Inline* s,BSTR input);
    ~WriteSession();
    REFCOUNT
    COMHR QueryInterface(REFIID id,void** out) override{
        if(!out)return E_POINTER;*out=nullptr;
        if(id!=IID_IUnknown&&id!=IID_ITfEditSession)return E_NOINTERFACE;
        *out=(ITfEditSession*)this;AddRef();return S_OK;
    }
    COMHR DoEditSession(TfEditCookie ec) override;
};
class Inline final:public ITfCompositionSink,public Counted {
    ITfContext* context;
    TfClientId tid;
    bool rejected=false,terminated=false;
    LONG back=0;
    BSTR shown=nullptr;
    void remember(BSTR text){SysFreeString(shown);shown=text;}
    bool owns(TfEditCookie ec,ITfRange* range){
        if(!shown){BOOL empty=FALSE;return SUCCEEDED(range->IsEmpty(ec,&empty))&&empty;}
        // Compare only the current composition, so external replacements survive cancellation.
        ULONG n=SysStringLen(shown),found=0;
        BSTR now=SysAllocStringLen(nullptr,n+1);if(!now)return false;
        HRESULT hr=range->GetText(ec,0,now,n+1,&found);
        bool same=SUCCEEDED(hr)&&found==n&&!memcmp(now,shown,n*sizeof(WCHAR));
        SysFreeString(now);return same;
    }
    void end(TfEditCookie ec){
        auto old=part;part=nullptr;remember(nullptr);
        if(old){old->EndComposition(ec);old->Release();}
    }
    HRESULT selection(TfEditCookie ec,ITfRange** r){
        TF_SELECTION s={};ULONG n=0;*r=nullptr;
        HRESULT hr=context->GetSelection(ec,TF_DEFAULT_SELECTION,1,&s,&n);
        if(FAILED(hr)||n!=1||!s.range)return E_FAIL;
        if(sensitive(context,ec,s.range)){drop(s.range);return E_ACCESSDENIED;}
        *r=s.range;return S_OK;
    }
    bool position(TfEditCookie ec,ITfRange* range,LONG offset){
        if(FAILED(range->Collapse(ec,TF_ANCHOR_END)))return false;
        if(offset>0){
            LONG moved=0;
            if(SUCCEEDED(range->ShiftStart(ec,-offset,&moved,nullptr))&&moved==-offset)
                return SUCCEEDED(range->Collapse(ec,TF_ANCHOR_START));
            range->Collapse(ec,TF_ANCHOR_END);
        }
        return true;
    }
    void caret(TfEditCookie ec,ITfRange* range,LONG offset=0){
        if(!position(ec,range,offset))return;
        TF_SELECTION s={};s.range=range;s.style.ase=TF_AE_NONE;
        context->SetSelection(ec,1,&s);
    }
    HRESULT start(TfEditCookie ec){
        ITfRange* range=nullptr;HRESULT hr=selection(ec,&range);
        if(FAILED(hr))return hr;
        // A nonempty selection must remain unchanged if the user cancels.
        BOOL empty=FALSE;
        ITfContextComposition* factory=nullptr;
        if(SUCCEEDED(range->IsEmpty(ec,&empty))&&empty &&
           SUCCEEDED(context->QueryInterface(IID_ITfContextComposition,(void**)&factory)) && factory){
            ITfComposition* created=nullptr;
            hr=factory->StartComposition(ec,range,this,&created);
            if(SUCCEEDED(hr))part=created;else drop(created);
            drop(factory);
        }
        drop(range);
        if(!part)rejected=true;
        return S_OK;
    }
    HRESULT replace(TfEditCookie ec,const WCHAR* text,UINT length,bool finish,bool cancel){
        if(!part)return E_UNEXPECTED;
        ITfRange* range=nullptr;
        HRESULT hr=part->GetRange(&range);
        if(FAILED(hr)||!range){end(ec);return E_ABORT;}
        if(!owns(ec,range)){
            drop(range);end(ec);return E_ABORT;
        }
        BSTR copy=finish?nullptr:SysAllocStringLen(text,length);
        if(!finish&&!copy){drop(range);return E_OUTOFMEMORY;}
        hr=range->SetText(ec,0,text,(LONG)length);
        if(SUCCEEDED(hr)){
            remember(copy);copy=nullptr;
            if(!cancel&&!terminated)caret(ec,range,finish?0:back);
        }
        SysFreeString(copy);drop(range);
        if(finish)end(ec);
        return hr;
    }
public:
    Tip* owner;
    ITfComposition* part=nullptr;
    Inline(Tip* o,ITfContext* c,TfClientId t):context(c),tid(t),owner(o){context->AddRef();}
    ~Inline(){drop(part);drop(context);SysFreeString(shown);}
    REFCOUNT
    COMHR QueryInterface(REFIID id,void** out) override{
        if(!out)return E_POINTER;*out=nullptr;
        if(id!=IID_IUnknown&&id!=IID_ITfCompositionSink)return E_NOINTERFACE;
        *out=(ITfCompositionSink*)this;AddRef();return S_OK;
    }
    COMHR OnCompositionTerminated(TfEditCookie ec,ITfComposition* c) override;
    bool atCaret(TfEditCookie ec){
        ITfRange *sel=nullptr,*range=nullptr;BOOL same=FALSE,empty=FALSE;
        if(part&&SUCCEEDED(part->GetRange(&range))&&range&&SUCCEEDED(selection(ec,&sel))&&
           SUCCEEDED(sel->IsEmpty(ec,&empty))&&empty&&position(ec,range,back))sel->IsEqualEnd(ec,range,TF_ANCHOR_END,&same);
        drop(sel);drop(range);return !!same;
    }
    HRESULT apply(TfEditCookie ec,BSTR b){
        if(terminated)return E_ABORT;
        if(!b)return part?replace(ec,L"",0,true,true):S_OK;
        if(unavailable(context))return E_ACCESSDENIED;
        UINT n=SysStringLen(b),commit=0,pos=1,cursor=0;
        if(!n||n>=8192)return E_INVALIDARG;
        if(b[0]==L'C'){
            if(n<9)return E_INVALIDARG;
            for(;pos<9;pos++){
                WCHAR v=b[pos];
                UINT& x=pos<5?commit:cursor;
                if(v>=L'0'&&v<=L'9')x=x*16+(v-L'0');
                else if(v>=L'A'&&v<=L'F')x=x*16+(v-L'A'+10);
                else return E_INVALIDARG;
            }
            if(commit>n-pos||cursor>n-pos-commit)return E_INVALIDARG;
        }else if(b[0]==L'D')commit=n-1;else return E_INVALIDARG;
        if(commit){
            HRESULT hr;
            if(part)hr=replace(ec,b+pos,commit,true,false);
            else{
                ITfRange* range=nullptr;hr=selection(ec,&range);
                if(SUCCEEDED(hr)){
                    hr=range->SetText(ec,0,b+pos,(LONG)commit);
                    if(SUCCEEDED(hr))caret(ec,range);
                    drop(range);
                }
            }
            if(FAILED(hr))return hr;
        }
        UINT len=n-pos-commit;const WCHAR* pre=b+pos+commit;
        if(!len)return part?replace(ec,L"",0,true,false):S_OK;
        if(rejected)return S_OK;
        if(!part){
            HRESULT hr=start(ec);
            if(FAILED(hr))return commit?S_OK:hr;
            if(!part)return S_OK;
        }
        LONG prior=back;back=(LONG)(len-cursor);
        if(shown&&len==SysStringLen(shown)&&!memcmp(shown,pre,len*sizeof(WCHAR))){
            if(prior!=back){
                ITfRange* range=nullptr;
                if(SUCCEEDED(part->GetRange(&range))&&range)caret(ec,range,back);
                drop(range);
            }
            return S_OK;
        }
        HRESULT hr=replace(ec,pre,len,false,false);
        if(FAILED(hr)&&!shown&&part){end(ec);rejected=true;return S_OK;}
        return commit?S_OK:hr;
    }
    HRESULT request(BSTR b,bool deferred=false){
        if(terminated)return E_ABORT;
        if(!b&&!part)return S_OK;
        auto op=new WriteSession(this,b);if(!op)return E_OUTOFMEMORY;
        HRESULT done=E_FAIL;
        HRESULT hr=context->RequestEditSession(tid,op,TF_ES_READWRITE|
            (deferred?TF_ES_ASYNCDONTCARE:TF_ES_SYNC),&done);
        op->Release();
        return FAILED(hr)?hr:done;
    }
};
WriteSession::WriteSession(Inline* s,BSTR input):state(s),message(input?SysAllocStringLen(input,SysStringLen(input)):nullptr){
    state->AddRef();
}
WriteSession::~WriteSession(){SysFreeString(message);drop(state);}
COMHR WriteSession::DoEditSession(TfEditCookie ec){return state->apply(ec,message);}
