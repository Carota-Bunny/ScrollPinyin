from pathlib import Path
import re,sys
h=Path(sys.argv[1]).read_text(encoding='utf8')
dest=Path(sys.argv[2]) / 'Store.cpp'
methods={
 "AdviseSink":"drop(sink);return punk->QueryInterface(IID_ITextStoreACPSink,(void**)&sink);",
 "UnadviseSink":"drop(sink);return S_OK;",
 "RequestLock":"if(!sink)return E_FAIL;*phrSession=sink->OnLockGranted(dwLockFlags);return S_OK;",
 "GetStatus":"pdcs->dwDynamicFlags=0;pdcs->dwStaticFlags=0;return S_OK;",
 "QueryInsert":"*pacpResultStart=acpTestStart;*pacpResultEnd=acpTestEnd;return S_OK;",
 "GetSelection":"*pcFetched=1;pSelection->acpStart=a;pSelection->acpEnd=b;pSelection->style.ase=TS_AE_END;pSelection->style.fInterimChar=FALSE;return S_OK;",
 "SetSelection":"a=pSelection->acpStart;b=pSelection->acpEnd;return S_OK;",
 "GetText":r"""if(acpEnd<0)acpEnd=wcslen(doc);
  if(acpStart<0||acpStart>acpEnd||acpEnd>(LONG)wcslen(doc))return E_INVALIDARG;
  ULONG count=acpEnd-acpStart;if(pchPlain&&cchPlainReq<count)count=cchPlainReq;
  if(pchPlain&&count)CopyMemory(pchPlain,doc+acpStart,count*sizeof(WCHAR));
  if(pcchPlainRet)*pcchPlainRet=pchPlain?count:0;
  if(pcRunInfoRet)*pcRunInfoRet=0;
  if(prgRunInfo&&cRunInfoReq&&count){prgRunInfo->uCount=count;prgRunInfo->type=TS_RT_PLAIN;if(pcRunInfoRet)*pcRunInfoRet=1;}
  if(pacpNext)*pacpNext=acpStart+count;return S_OK;""",
 "SetText":"""if(acpStart<0||acpStart>acpEnd||acpEnd>(LONG)wcslen(doc)||wcslen(doc)+cch>=255)return E_INVALIDARG;
   MoveMemory(doc+acpStart+cch,doc+acpEnd,(wcslen(doc)-acpEnd+1)*sizeof(WCHAR));
   if(cch)CopyMemory(doc+acpStart,pchText,cch*sizeof(WCHAR));
   if(pChange){pChange->acpStart=acpStart;pChange->acpOldEnd=acpEnd;pChange->acpNewEnd=acpStart+cch;}
   a=b=acpStart+(LONG)cch;return S_OK;""",
 "InsertTextAtSelection":"""if(pacpStart)*pacpStart=a;if(pacpEnd)*pacpEnd=b;
  if(dwFlags&TS_IAS_QUERYONLY)return S_OK;
  HRESULT hr=SetText(0,a,b,pchText,cch,pChange);if(pacpEnd)*pacpEnd=b;return hr;""",
 "GetActiveView":"*pvcView=1;return S_OK;",
 "GetTextExt":"*prc=RECT{20,40,21,60};*pfClipped=FALSE;return S_OK;",
 "GetScreenExt":"*prc=RECT{0,0,500,500};return S_OK;",
 "GetWnd":"*phwnd=nullptr;return S_OK;",
 "GetEndACP":"*pacp=(LONG)wcslen(doc);return S_OK;",
 "RequestSupportedAttrs":"return S_OK;",
 "RequestAttrsAtPosition":"return S_OK;",
 "RequestAttrsTransitioningAtPosition":"return S_OK;",
 "FindNextAttrTransition":"*pacpNext=acpHalt;*pfFound=false;*plFoundOffset=0;return S_OK;",
 "RetrieveRequestedAttrs":"*pcFetched=0;return S_OK;"
}
out=[r'''
#include "Tip.cpp"
#include <stdio.h>
struct TestDoc final:public ITextStoreACP,public ITfContextOwnerCompositionSink{
    ITextStoreACPSink* sink=nullptr;
    WCHAR doc[256]=L"A|B";
    LONG a=1,b=1;
    int opened=0,closed=0;
    ULONG STDMETHODCALLTYPE AddRef() override{return 1;}
    ULONG STDMETHODCALLTYPE Release() override{return 1;}
    COMHR QueryInterface(REFIID id,void** p) override{
        *p=nullptr;
        if(id==IID_IUnknown||id==IID_ITextStoreACP)*p=(ITextStoreACP*)this;
        if(id==IID_ITfContextOwnerCompositionSink)*p=(ITfContextOwnerCompositionSink*)this;
        return *p?S_OK:E_NOINTERFACE;
    }
    COMHR OnStartComposition(ITfCompositionView*,BOOL* ok) override{*ok=TRUE;opened++;return S_OK;}
    COMHR OnUpdateComposition(ITfCompositionView*,ITfRange*) override{return S_OK;}
    COMHR OnEndComposition(ITfCompositionView*) override{closed++;return S_OK;}
''']
i=h.index('ITextStoreACP : public')
b=re.sub(r'\s+',' ',h[i:h.index('};',i)])
for ty,method,params in re.findall(r'virtual (.*?) STDMETHODCALLTYPE (\w+)\((.*?)\) = 0;',b):
 out.append('COMHR '+method+'('+params+')override{'+methods.get(method,'return E_NOTIMPL;')+'}')
out.append(r'''
};
#define OK(e) do{HRESULT h=(e);if(FAILED(h)){printf("Error 0x%08lx on %s\n",h,#e);return 51;}}while(0)
int main(){
    ITfThreadMgrEx* mgr=nullptr;ITfDocumentMgr* dm=nullptr;ITfContext* ctx=nullptr;
    TfClientId id=0;TfEditCookie ec=0;TestDoc doc;
    OK(CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED));
    OK(CoCreateInstance(CLSID_TF_ThreadMgr,nullptr,CLSCTX_INPROC_SERVER,IID_ITfThreadMgrEx,(void**)&mgr));
    OK(mgr->ActivateEx(&id,TF_TMF_NOACTIVATETIP));
    OK(mgr->CreateDocumentMgr(&dm));
    OK(dm->CreateContext(id,0,(ITextStoreACP*)&doc,&ctx,&ec));OK(dm->Push(ctx));
    auto run=[&](Inline* state,const WCHAR* message,const WCHAR* expected,int caret){
        BSTR msg=message?SysAllocString(message):nullptr;
        HRESULT hr=state->request(msg);SysFreeString(msg);
        bool pass=SUCCEEDED(hr)&&!wcscmp(doc.doc,expected)&&doc.a==caret&&doc.b==caret;
        printf("TSF %d-bit %s, hr=%08lx length=%d selection=%ld..%ld opened=%d closed=%d\n",(int)sizeof(void*)*8,pass?"OK":"FAIL",hr,(int)wcslen(doc.doc),doc.a,doc.b,doc.opened,doc.closed);
        return pass;
    };
    Inline* state=new Inline(nullptr,ctx,id);
    bool pass=run(state,L"C00000001n",L"An|B",2)&&run(state,L"C00000002ni",L"Ani|B",3)
     &&run(state,L"C00000006ni hao",L"Ani hao|B",7)&&run(state,L"C00000003ni hao",L"Ani hao|B",4)&&run(state,L"C00000006ni hao",L"Ani hao|B",7)&&run(state,L"D\u4f60\u597d",L"A\u4f60\u597d|B",3);
    drop(state);
    state=new Inline(nullptr,ctx,id);
    pass=pass&&run(state,L"C00000002yi",L"A\u4f60\u597dyi|B",5)&&run(state,L"C00000001y",L"A\u4f60\u597dy|B",4)
     &&run(state,L"D",L"A\u4f60\u597d|B",3);
    drop(state);
    state=new Inline(nullptr,ctx,id);
    pass=pass&&run(state,L"C00000004wang",L"A\u4f60\u597dwang|B",7)&&run(state,nullptr,L"A\u4f60\u597d|B",3);
    drop(state);
    state=new Inline(nullptr,ctx,id);
    pass=pass&&run(state,L"C00000002yi",L"A\u4f60\u597dyi|B",5)&&run(state,L"C00010002\u4e00ge",L"A\u4f60\u597d\u4e00ge|B",6)
     &&run(state,L"D\u4e2a",L"A\u4f60\u597d\u4e00\u4e2a|B",5);
    drop(state);
    pass=pass&&doc.opened==5&&doc.closed==5;
    dm->Pop(TF_POPF_ALL);drop(ctx);drop(dm);mgr->Deactivate();drop(mgr);CoUninitialize();
    return pass?0:52;
}
''')
dest.write_text('\n'.join(out),encoding='utf-8')

