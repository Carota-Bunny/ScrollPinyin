using System;
using System.Collections.Generic;
using Microsoft.Win32;
namespace ScrollLab {
 internal sealed class Prefs {
    public const string Base=@"Software\ScrollPinyin\";
    public int Rows=5,Memory=1,Speed=1;
    public bool Glide=true,Hover=true,Steady=true;
    public static int Get(RegistryKey k,string name,int fallback,int lo,int hi){
        object v=k==null?null:k.GetValue(name);
        return v is int&&(int)v>=lo&&(int)v<=hi?(int)v:fallback;
    }
    public static Prefs Read(){
        var p=new Prefs();
        try{
            using(var k=Registry.CurrentUser.OpenSubKey(Base+"Options")){
                p.Memory=Get(k,"Memory",1,0,2);p.Rows=Get(k,"Rows",5,3,7);
                p.Speed=Get(k,"Speed",1,0,2);
                p.Glide=Get(k,"Glide",1,0,1)!=0;p.Hover=Get(k,"Hover",1,0,1)!=0;
                p.Steady=Get(k,"Steady",1,0,1)!=0;
            }
        }catch{}
        return p;
    }
    public void Save(){
        using(var k=Registry.CurrentUser.CreateSubKey(Base+"Options")){
            k.SetValue("Rows",Rows);k.SetValue("Speed",Speed);k.SetValue("Memory",Memory);
            k.SetValue("Glide",Glide?1:0);k.SetValue("Hover",Hover?1:0);k.SetValue("Steady",Steady?1:0);
            k.SetValue("Revision",Guid.NewGuid().GetHashCode());
        }
    }
 }
}
