using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// NVIDIA DRS v1 buffers, sizes and function IDs per nvapi.h and nvapi_interface.h.
// The unlisted setting is experimental. Read per-application state afresh each time.
internal sealed class ShaderProfile : IDisposable {
    internal const uint HeapId=0x001abc0f;
    const int AppBytes=12296, ProfileBytes=4116, SettingBytes=12320, NameBytes=4096;
    const int CurrentOffset=8220, MissingApp=-166, MissingSetting=-160;
    internal sealed class State {
        internal bool Found,HasValue,Local,Factory,Base;
        internal string Name="",Exe="";
        internal uint Value,Count;
        public override string ToString(){
            return !Found?"no application profile":String.Format("{0}, app='{1}', apps={2}, predef={3}, base={4}, local={5}, value={6}",Name,Exe,Count,Factory,Base,Local,HasValue?("0x"+Value.ToString("X8")):"unset");
        }
    }
    [DllImport("nvapi64.dll",EntryPoint="nvapi_QueryInterface",ExactSpelling=true,CallingConvention=CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern IntPtr Query(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Start();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Begin(out IntPtr s);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int SessionOp(IntPtr s);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int BaseOp(IntPtr s,out IntPtr p);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int FindApp(IntPtr s,[In,Out]byte[] name,out IntPtr p,[In,Out]byte[] application);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int ProfileOp(IntPtr s,IntPtr p,[In,Out]byte[] record);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int ValueOp(IntPtr s,IntPtr p,uint key,[In,Out]byte[] value);
    static T Api<T>(uint id) where T:class{
        IntPtr fn=Query(id);
        if(fn==IntPtr.Zero)throw new NotSupportedException("Missing NVIDIA driver interface.");
        return (T)(object)Marshal.GetDelegateForFunctionPointer(fn,typeof(T));
    }
    static void Check(int rc,string action){ if(rc!=0)throw new InvalidOperationException("NVIDIA "+action+" failed ("+rc+")."); }
    static byte[] Record(int n){var b=new byte[n];Put(b,0,(uint)n|0x10000);return b;}
    static void Put(byte[] b,int pos,uint n){Buffer.BlockCopy(BitConverter.GetBytes(n),0,b,pos,4);}
    static void WriteName(byte[] b,int pos,string name){
        if(name.Length>=2048 || name.IndexOf('\0')>=0)throw new InvalidDataException("Invalid profile name.");
        Encoding.Unicode.GetBytes(name,0,name.Length,b,pos);
    }
    static string ReadName(byte[] b,int pos){return Encoding.Unicode.GetString(b,pos,NameBytes).Split('\0')[0];}
    IntPtr session,baseProfile;
    bool initialized;
    public ShaderProfile(){
        try{
            Check(Api<Start>(0x0150e828)(),"initialization");initialized=true;
            Check(Api<Begin>(0x0694d52e)(out session),"open");
            Check(Api<SessionOp>(0x375dbd6b)(session),"load");
            Check(Api<BaseOp>(0xda8466a0)(session,out baseProfile),"base profile");
        }catch{Dispose();throw;}
    }
    public void Dispose(){
        if(session!=IntPtr.Zero){Api<SessionOp>(0xdad9cff8)(session);session=IntPtr.Zero;}
        if(initialized){Api<Start>(0xd22bdd7e)();initialized=false;}
    }
    State Find(string path,out IntPtr profile){
        var name=new byte[NameBytes];WriteName(name,0,path);
        var app=Record(AppBytes);
        int rc=Api<FindApp>(0xeee566b2)(session,name,out profile,app);
        if(rc==MissingApp)return new State();
        Check(rc,"application lookup");
        var state=Describe(profile);state.Exe=ReadName(app,8);
        return state;
    }
    State Describe(IntPtr profile){
        if(profile==IntPtr.Zero)throw new InvalidDataException("Invalid NVIDIA profile.");
        var info=Record(ProfileBytes);
        Check(Api<ProfileOp>(0x61cd6fd6)(session,profile,info),"profile details");
        var s=new State{Found=true,Name=ReadName(info,4),Count=BitConverter.ToUInt32(info,4108),Factory=BitConverter.ToUInt32(info,4104)!=0,Base=profile==baseProfile};
        var opt=Record(SettingBytes);
        int rc=Api<ValueOp>(0x73bf8338)(session,profile,HeapId,opt);
        if(rc==MissingSetting)return s;
        Check(rc,"shader memory read");
        if(BitConverter.ToUInt32(opt,4100)!=HeapId || BitConverter.ToUInt32(opt,4104)!=0)throw new InvalidDataException("Unexpected NVIDIA setting type.");
        s.HasValue=true;s.Value=BitConverter.ToUInt32(opt,CurrentOffset);s.Local=BitConverter.ToUInt32(opt,4108)==0;
        return s;
    }
    internal State Read(string path){IntPtr ignored;return Find(path,out ignored);}
    internal State Global(){return Describe(baseProfile);}
}
