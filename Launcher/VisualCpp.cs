using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

// Only VODKA 0.7.3 needs the separate x64 runtime. LARP ships its own DLLs.
internal static class VisualCpp {
    internal enum Need { Ready, Install, Repair, LocalConflict, NewerBroken }
    static readonly string[] Libraries = { "msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll" };
    // The pinned VODKA binary uses the 14.51 linker. Do not require a 14.52
    // upgrade on a working 14.51 installation just because we ship a newer pin.
    static readonly Version Minimum = new Version(14,51,0,0);
    static readonly Version Package = new Version(14,52,37025,0);
    const string Digest = "7ACA0477C32519E54D888102ECF02495C8C05F83D61858A73BF75958DDC29835";
    const string Url = "https://download.visualstudio.microsoft.com/download/pr/abe25094-a33b-4d5d-8ada-f9e2e1bdd7a0/" + Digest + "/VC_redist.x64.exe";
    internal const string Missing = "VODKA needs Visual C++ x64. Choose a game folder, then select Check files.";
    internal const string Restart = "Microsoft setup requires a restart. Restart Windows before playing VODKA.";

    static Version Registered() {
        Version best = null;
        foreach (var view in new[]{RegistryView.Registry64, RegistryView.Registry32}) {
            try {
                using (var hklm=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view))
                using (var key=hklm.OpenSubKey(@"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64")) {
                    if (key==null || !Object.Equals(key.GetValue("Installed"),1)) continue;
                    Version version;
                    if (!Version.TryParse(Convert.ToString(key.GetValue("Version","")).Trim().TrimStart('v','V'),out version)) {
                        int major=(int)key.GetValue("Major",0), minor=(int)key.GetValue("Minor",0);
                        int bld=(int)key.GetValue("Bld",0), rev=(int)key.GetValue("Rbld",0);
                        version=new Version(major,minor,bld,rev);
                    }
                    if (version.Revision<0 && version.Build>=0) version=new Version(version.Major,version.Minor,version.Build,0);
                    if (best==null || version>best) best=version;
                }
            } catch (UnauthorizedAccessException) {} catch (System.Security.SecurityException) {}
              catch (IOException) {} catch (InvalidCastException) {} catch (ArgumentException) {}
        }
        return best;
    }

    // Do not load code from the folder being checked. In particular, DLLs in
    // the game directory are not in the startup search path of vodka.exe.
    static Version LibraryVersion(string file) {
        if (!File.Exists(file)) return null;
        try {
            using (var reader=new BinaryReader(File.OpenRead(file))) {
                if (reader.BaseStream.Length<64 || reader.ReadUInt16()!=0x5a4d) return null;
                reader.BaseStream.Position=60;
                int header=reader.ReadInt32();
                if (header<64 || header>reader.BaseStream.Length-26) return null;
                reader.BaseStream.Position=header;
                if (reader.ReadUInt32()!=0x4550 || reader.ReadUInt16()!=0x8664) return null;
                reader.BaseStream.Position=header+24;
                if (reader.ReadUInt16()!=0x20b) return null;
                var info=FileVersionInfo.GetVersionInfo(file);
                return new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart,info.FilePrivatePart);
            }
        } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
          catch (Win32Exception) { return null; }
    }

    internal static Need Inspect(string root, string system, Version registered) {
        bool missing=false;
        foreach (string dll in Libraries) {
            string local=Path.Combine(root,dll);
            bool adjacent=File.Exists(local);
            Version found=LibraryVersion(adjacent?local:Path.Combine(system,dll));
            if (found!=null && found>=Minimum) continue;
            if (adjacent) return Need.LocalConflict; // installing system-wide cannot replace a shadowing file
            missing=true;
        }
        if (!missing) return Need.Ready;
        if (registered==null || registered<Package) return Need.Install;
        return registered==Package?Need.Repair:Need.NewerBroken;
    }

    internal static Need Detect(string root) {
        return Inspect(root,Environment.SystemDirectory,Registered());
    }

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    sealed class TrustFile {
        public uint size=(uint)Marshal.SizeOf(typeof(TrustFile));
        [MarshalAs(UnmanagedType.LPWStr)] public string path;
        public IntPtr handle=IntPtr.Zero, subject=IntPtr.Zero;
    }
    [StructLayout(LayoutKind.Sequential)]
    sealed class TrustData {
        public uint size=(uint)Marshal.SizeOf(typeof(TrustData));
        public IntPtr policy=IntPtr.Zero,client=IntPtr.Zero;
        public uint ui=2,revocation=0,choice=1; // WTD_UI_NONE, WTD_CHOICE_FILE
        public IntPtr file=IntPtr.Zero;
        public uint action=0;
        public IntPtr state=IntPtr.Zero,url=IntPtr.Zero;
        public uint flags=0,context=0;
        public IntPtr signatures=IntPtr.Zero;
    }
    [DllImport("wintrust.dll",ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int WinVerifyTrust(IntPtr parent,ref Guid action,[In,Out] TrustData data);

    internal static void VerifyMicrosoft(string file) {
        var target=new TrustFile{path=file};
        var data=new TrustData();
        Guid policy=new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        data.file=Marshal.AllocHGlobal(Marshal.SizeOf(target));
        try {
            Marshal.StructureToPtr(target,data.file,false);
            try {
                if (WinVerifyTrust(new IntPtr(-1),ref policy,data)!=0)
                    throw new InvalidDataException("Windows could not verify the Microsoft installer signature.");
            } finally { Marshal.DestroyStructure(data.file,typeof(TrustFile)); }
        } finally { Marshal.FreeHGlobal(data.file); }
        using (var signer=new X509Certificate2(X509Certificate.CreateFromSignedFile(file))) {
            if (signer.GetNameInfo(X509NameType.SimpleName,false)!="Microsoft Corporation")
                throw new InvalidDataException("Unexpected Visual C++ installer publisher.");
        }
    }

    internal static void VerifyPackage(string file) {
        RuntimeSetup.Verify(file,Digest);
        VerifyMicrosoft(file);
    }

    internal static string Arguments(Need need) {
        if (need!=Need.Install && need!=Need.Repair) throw new InvalidOperationException("No installer needed.");
        return (need==Need.Repair?"/repair":"/install")+" /passive /norestart";
    }

    internal static int ExitCode(int raw) {
        return (raw & unchecked((int)0xffff0000))==unchecked((int)0x80070000)?raw & 0xffff:raw;
    }

    internal static void CheckResult(int raw, Need after) {
        int code=ExitCode(raw);
        if (code==3010 || code==1641) throw new InvalidOperationException(Restart);
        if (code==1602 || code==1223) throw new OperationCanceledException("Microsoft setup was canceled.");
        if (code!=0 && code!=1638)
            throw new InvalidOperationException("Microsoft Visual C++ setup failed (code "+code+").");
        if (after!=Need.Ready) throw new InvalidOperationException("Visual C++ x64 is still missing or damaged. Repair it in Windows Installed apps.");
    }

    // Tests supply a recorder for the final launch and a fresh, isolated probe.
    // The URL, hash and publisher checks are identical in both paths.
    internal static void Setup(string home, Func<Need> probe, Func<ProcessStartInfo,int> run) {
        Need need=probe();
        if (need==Need.Ready) return;
        Arguments(need);
        string dir=Path.Combine(home,"vc-"+Guid.NewGuid().ToString("N"));
        if (Directory.Exists(dir)) throw new IOException("Setup folder already exists.");
        Directory.CreateDirectory(dir);
        string file=Path.Combine(dir,"VC_redist.x64.exe");
        try {
            RuntimeSetup.Fetch(Url,file,CancellationToken.None,true);
            using (var locked=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                VerifyPackage(file);
                need=probe();
                if (need==Need.Ready) return;
                var start=new ProcessStartInfo(file,Arguments(need)) {
                    WorkingDirectory=dir,UseShellExecute=true
                };
                int result=run(start);
                CheckResult(result,probe());
            }
        } finally {
            try { File.Delete(file);Directory.Delete(dir,false); }
            catch (IOException) {} catch (UnauthorizedAccessException) {}
        }
    }

    internal static int RunInstaller(ProcessStartInfo start) {
        try {
            using (var process=Process.Start(start)) {
                if (process==null) throw new InvalidOperationException("Windows could not start Microsoft setup.");
                process.WaitForExit();
                return process.ExitCode;
            }
        } catch (Win32Exception error) {
            if (error.NativeErrorCode==1223) throw new OperationCanceledException("Windows setup was canceled.");
            throw;
        }
    }
}

internal sealed partial class LauncherScreen {
    bool restartRequired;

    // Never run the game as a continuation of an installer. A second, explicit
    // Play click goes through the full preflight again.
    bool VisualCppReady() {
        if (!config.Vodka) return true;
        if (verifying || isBusy) return false;
        try {
            if (restartRequired) { Notice(VisualCpp.Restart,true);return false; }
            string root=config.Root, home=config.Home;
            var need=VisualCpp.Detect(root);
            if (need==VisualCpp.Need.Ready) return true;
            if (need==VisualCpp.Need.LocalConflict) {
                Notice("Incompatible C++ DLL in the VODKA folder. Choose a clean VODKA installation.",true);
                return false;
            }
            if (need==VisualCpp.Need.NewerBroken) {
                Notice("Repair the newer Microsoft Visual C++ x64 runtime in Windows Installed apps.",true);
                return false;
            }
            config.VerifyBase();
            string action=need==VisualCpp.Need.Repair?"repair":"install";
            string prompt="VODKA needs the Microsoft Visual C++ v14 x64 runtime. Download the signed Microsoft installer (18 MiB) and "+action+" it now?\n\nWindows may ask for administrator approval. Setup will not restart Windows or start the game.";
            if (MessageBox.Show(Window,prompt,"VODKA prerequisites",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) {
                Notice(VisualCpp.Missing,true);return false;
            }
            var dispatcher=Window.Dispatcher;
            verifying=true;
            Notice("Setting up Microsoft Visual C++ x64. Check for a Windows approval prompt.",false);
            Task.Run(delegate {
                string problem=null;
                try {
                    VisualCpp.Setup(home,()=>VisualCpp.Detect(root),VisualCpp.RunInstaller);
                } catch (Exception e) { problem=e.Message; }
                dispatcher.BeginInvoke(new Action(delegate {
                    verifying=false;
                    restartRequired=problem==VisualCpp.Restart;
                    if (problem!=null) { Notice(problem,true);return; }
                    if (config.GamePresent()) VerifyRuntime();
                    else Notice("Visual C++ x64 verified. Choose your game folder.",false);
                }));
            });
        } catch (Exception e) { verifying=false;Notice(e.Message,true); }
        return false;
    }
}
