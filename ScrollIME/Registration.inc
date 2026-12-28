EXPORT ScrollProbe(IDispatch* local){
    IClassFactory* maker=nullptr;ITfTextInputProcessor* tip=nullptr;
    HRESULT hr=DllGetClassObject(TIP,IID_IClassFactory,(void**)&maker);
    if(FAILED(hr))return hr;
    hr=maker->CreateInstance(nullptr,IID_ITfTextInputProcessor,(void**)&tip);
    drop(maker);if(FAILED(hr))return hr;
    ITfKeyEventSink* ks=nullptr;hr=tip->QueryInterface(IID_ITfKeyEventSink,(void**)&ks);
    drop(ks);drop(tip);if(FAILED(hr))return hr;
    IDispatch* port=local;
    if(local)local->AddRef();
    else hr=CoCreateInstance(HOST,nullptr,CLSCTX_LOCAL_SERVER,IID_IDispatch,(void**)&port);
    if(FAILED(hr))return hr;
    RECT area={140014,30,21,50};BSTR out=nullptr;
    hr=exchange(port,CHECK,area,nullptr,&out);
    if(SUCCEEDED(hr)){
        if(out&&!wcscmp(out,L"D1"))hr=S_FALSE; // compatible old host still running
        else if(!out||wcscmp(out,L"D14"))hr=E_UNEXPECTED;
    }
    SysFreeString(out);
    if(local && SUCCEEDED(hr)){
        const WCHAR sample[]=L"nihao";
        for(int i=0;i<5 && SUCCEEDED(hr);++i){
            hr=exchange(port,sample[i],area,nullptr,&out);
            if(SUCCEEDED(hr)&&out[0]!=L'C')hr=E_FAIL;
            SysFreeString(out);
        }
        if(SUCCEEDED(hr)){
            hr=exchange(port,SPACE,area,nullptr,&out);
            if(SUCCEEDED(hr)&&wcscmp(out,L"D\u4f60\u597d"))hr=E_FAIL;
            SysFreeString(out);
        }
    }
    drop(port);return hr;
}
// The existing language profile and its keyboard category stay intact.
// The updater persists the previous category state before adding tray support.
static HRESULT trayCategory(int op){
    ITfCategoryMgr* mgr=nullptr;
    HRESULT hr=CoCreateInstance(CLSID_TF_CategoryMgr,nullptr,CLSCTX_INPROC_SERVER,
                                IID_ITfCategoryMgr,(void**)&mgr);
    if(FAILED(hr))return hr;
    if(op==3)hr=mgr->RegisterCategory(TIP,kTraySupport,TIP);
    else if(op==-3)hr=mgr->UnregisterCategory(TIP,kTraySupport,TIP);
    else{
        IEnumGUID* it=nullptr;
        hr=mgr->EnumCategoriesInItem(TIP,&it);
        if(SUCCEEDED(hr)&&it){
            GUID id={};ULONG count=0;
            while((hr=it->Next(1,&id,&count))==S_OK){
                if(!count){hr=E_UNEXPECTED;break;}
                if(id==kTraySupport)break;
            }
        }else if(hr==S_OK)hr=E_UNEXPECTED;
        drop(it);
    }
    drop(mgr);return hr;
}
EXPORT ScrollProfile(int op,LPCWSTR icon){
    if(op==3||op==-3||op==4)return trayCategory(op);
    ITfInputProcessorProfiles* ps=nullptr;ITfCategoryMgr* cm=nullptr;
    HRESULT hr=CoCreateInstance(CLSID_TF_InputProcessorProfiles,nullptr,CLSCTX_INPROC_SERVER,IID_ITfInputProcessorProfiles,(void**)&ps);
    if(FAILED(hr))return hr;
    const WCHAR desc[]=L"\u5377\u8f74\u62fc\u97f3";
    const LANGID lang=0x0804;
    if(op==0){
        BSTR label=nullptr;
        hr=ps->GetLanguageProfileDescription(TIP,lang,PROFILE,&label);
        if(SUCCEEDED(hr)&&(!label||wcscmp(label,desc)))hr=E_FAIL;
        SysFreeString(label);drop(ps);return hr;
    }
    if(op==2){
        BOOL yes=FALSE;
        hr=ps->IsEnabledLanguageProfile(TIP,lang,PROFILE,&yes);
        drop(ps);return FAILED(hr)?hr:(yes?S_OK:S_FALSE);
    }
    hr=CoCreateInstance(CLSID_TF_CategoryMgr,nullptr,CLSCTX_INPROC_SERVER,IID_ITfCategoryMgr,(void**)&cm);
    if(FAILED(hr)){drop(ps);return hr;}
    if(op==1 && icon && *icon){
        hr=ps->Register(TIP);
        if(SUCCEEDED(hr))hr=ps->AddLanguageProfile(TIP,lang,PROFILE,desc,lstrlenW(desc),icon,lstrlenW(icon),0);
        if(SUCCEEDED(hr))hr=cm->RegisterCategory(TIP,GUID_TFCAT_TIP_KEYBOARD,TIP);
        if(FAILED(hr)){ps->RemoveLanguageProfile(TIP,lang,PROFILE);ps->Unregister(TIP);}
    } else if(op==-1){
        cm->UnregisterCategory(TIP,GUID_TFCAT_TIP_KEYBOARD,TIP);
        ps->RemoveLanguageProfile(TIP,lang,PROFILE);
        hr=ps->Unregister(TIP);
    } else hr=E_INVALIDARG;
    drop(cm);drop(ps);return hr;
}
