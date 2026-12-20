using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

// Each install is staged in its own directory. Never install native mods next
// to a story executable. Only user-confirmed setup contacts the release host.
internal sealed partial class LauncherConfig {
    const string Release="https://github.com/traidy2222/FasterMP/releases/download/p11.201/";
    const string ModZip="10090A539220CE4FE82D163E5B7599E10845274868EEC575F301D0141D3964C8";
    const string ServerZip="67A0A4B7BA5209F4C04C21949E873A1B88C7D4B49C26F85F7773E02DBA611ED0";
    const string Picture=@"data\7952987A\settings.ini";
    const string ServerSettings="who = \"home\"\nopen_port = false\nbind = \"127.0.0.1:30120\"\nmax_players = 8\nsame_build = true\nupdate_resources = false\n[list]\nenabled = false\nname = \"Legends\"\n";
    internal string MultiplayerHome {get{return Path.Combine(Home,"FasterMP");}}
    internal string ClientFolder {get{return Path.Combine(MultiplayerHome,"Client-0.8.1-p11.201");}}
    internal string ServerFolder {get{return Path.Combine(MultiplayerHome,"Server-p11.201");}}
    internal ProcessStartInfo CheckedPlan;
    internal bool PackagePresent(bool server){return Directory.Exists(server?ServerFolder:ClientFolder);}
    internal static void StripModeVariables(ProcessStartInfo plan){
        foreach(string k in plan.EnvironmentVariables.Keys.Cast<string>().Where(key=>
            key.StartsWith("SIXM_",StringComparison.OrdinalIgnoreCase)||
            key.StartsWith("LARP_",StringComparison.OrdinalIgnoreCase)).ToArray())
            plan.EnvironmentVariables.Remove(k);
    }
    static void Plain(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("Linked multiplayer or profile folders are unsupported.");
    }
    static void CheckPath(string path){
        for(string p=Path.GetFullPath(path);!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p))Plain(p);
    }
    static void CheckProfile(string dir,int depth=0){
        if(depth>20)throw new InvalidDataException("Check the multiplayer folder structure.");
        Plain(dir);
        foreach(string path in Directory.EnumerateFileSystemEntries(dir)){
            Plain(path);
            if(Directory.Exists(path))CheckProfile(path,depth+1);
        }
    }
    internal void SeparateStory(){
        if(!Vodka)return;
        string path=Path.GetFullPath(Root).TrimEnd('\\')+"\\";
        string managed=Path.GetFullPath(MultiplayerHome).TrimEnd('\\')+"\\";
        if(path.StartsWith(managed,StringComparison.OrdinalIgnoreCase) ||
           managed.StartsWith(path,StringComparison.OrdinalIgnoreCase) ||
           File.Exists(Path.Combine(Root,".legends-multiplayer")) ||
           File.Exists(Path.Combine(Root,@"mods\sixm_host.dll")))
            throw new InvalidDataException("Choose your unmodified VODKA story folder, separate from FasterMP.");
    }
    static IEnumerable<string[]> Manifest(string resource){
        using(var stream=LegendsLauncher.Resource(resource))
        using(var reader=new StreamReader(stream)){
            string line;
            while((line=reader.ReadLine())!=null)if(line.Length!=0)yield return line.Split('\t');
        }
    }
    static void VerifiedCopy(string src,string dest,string rel,string digest,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var source=Path.Combine(src,rel);
        CheckPath(source);
        RuntimeSetup.Verify(source,digest);
        var output=RuntimeSetup.Child(dest,rel);
        File.Copy(source,output,false);
        RuntimeSetup.Verify(output,digest);
    }
    void CopyRenderer(string dest,CancellationToken token){
        VerifyBase();
        CheckPath(Root);
        VerifiedCopy(Root,dest,"vodka.exe",VodkaHash,token);
        foreach(var row in Manifest("packages.tsv")){
            if(row[0]=="member"||row[0]=="direct")VerifiedCopy(Root,dest,row[4],row[3],token);
        }
        // VerifyVodkaShaders allows exactly the pinned two-level shader tree.
        foreach(var sub in new[]{"shader-replace","shader-replace/nvidia-od"}){
            foreach(var file in Directory.EnumerateFiles(Path.Combine(Root,sub))){
                token.ThrowIfCancellationRequested();
                Plain(file);
                var name=Path.GetFileName(file);
                if(name.Equals("desktop.ini",StringComparison.OrdinalIgnoreCase)||name.Equals("thumbs.db",StringComparison.OrdinalIgnoreCase))continue;
                File.Copy(file,RuntimeSetup.Child(dest,sub+"/"+name),false);
            }
        }
        VerifyVodkaShaders(dest);
        File.WriteAllText(Path.Combine(dest,"vodka-portable.txt"),"");
        File.WriteAllText(Path.Combine(dest,".legends-multiplayer"),"FasterMP p11.201");
        foreach(string name in new[]{"data","cache",@"local\larp\logs",@"local\larp\mods-data\sixm"})
            Directory.CreateDirectory(Path.Combine(dest,name));
        foreach(string name in new[]{@"mods-data\sixm\no-autojoin.txt",@"mods-data\sixm\no-update.txt",@"logs\.sixm-reports-off"})
            File.WriteAllBytes(Path.Combine(dest,"local","larp",name),new byte[0]);
        string keys=Path.Combine(Root,@"data\bindings.ini");
        if(File.Exists(keys)){CheckPath(keys);File.Copy(keys,Path.Combine(dest,@"data\bindings.ini"),false);}
        MirrorGraphics(dest);
    }
    void MirrorGraphics(string dest){
        var src=Path.Combine(Root,Picture);
        CheckPath(src);
        string file=Path.Combine(dest,Picture);
        if(File.Exists(file))CheckPath(file);
        if(new FileInfo(src).Length>1024*1024)throw new InvalidDataException("Check the VODKA graphics profile.");
        var data=File.ReadAllBytes(src);
        if(!File.Exists(file)||!File.ReadAllBytes(file).SequenceEqual(data))WriteFile(file,data);
        if(!File.ReadAllBytes(file).SequenceEqual(data))throw new IOException("Graphics settings could not be copied.");
    }
    static void ExtractFaster(string file,string dest,bool server,CancellationToken token){
        using(var zip=ZipFile.OpenRead(file)){
            long size=0;
            foreach(var entry in zip.Entries){
                token.ThrowIfCancellationRequested();
                string name=entry.FullName;
                if(entry.Name.Length==0)continue;
                if(server){
                    const string prefix="sixm-server-p11/";
                    if(!name.StartsWith(prefix,StringComparison.Ordinal))throw new InvalidDataException("Unknown FasterMP package.");
                    name=name.Substring(prefix.Length);
                    if(!name.StartsWith("resources/",StringComparison.Ordinal)&&!new[]{"sixm-server.exe","admins.txt","NUI.md","HOSTING.md"}.Contains(name))continue;
                }else{
                    if(!new[]{"sixm.dll","sixm_host.dll","LICENSE.txt","RNNOISE-LICENSE.txt","README.txt","host-source.json"}.Contains(name))continue;
                    name="mods/"+name;
                }
                if(entry.Length>128*1024*1024-size)throw new InvalidDataException("FasterMP archive too large.");
                size+=entry.Length;
                entry.ExtractToFile(RuntimeSetup.Child(dest,name),false);
            }
        }
        if(server)File.WriteAllText(Path.Combine(dest,"legend.toml"),ServerSettings);
    }
    internal void InstallFaster(bool server,Action<string> status,CancellationToken token,string cache=null){
        if(!Vodka)throw new InvalidOperationException("Select VODKA to set up FasterMP.");
        if(!server){SeparateStory();VerifyBase();}
        CheckPath(Home);
        Directory.CreateDirectory(MultiplayerHome);
        Plain(MultiplayerHome);
        var dest=server?ServerFolder:ClientFolder;
        if(Directory.Exists(dest)||File.Exists(dest))throw new IOException("Existing FasterMP folder preserved. Use Check files.");
        string stage=Path.Combine(MultiplayerHome,"setup-"+Guid.NewGuid().ToString("N"));
        if(Directory.Exists(stage))throw new IOException("Unexpected setup folder.");
        Directory.CreateDirectory(stage);
        try{
            string input=Path.Combine(stage,"release.zip");
            string digest=server?ServerZip:ModZip;
            if(status!=null)status("Verifying FasterMP build 196…");
            token.ThrowIfCancellationRequested();
            if(cache!=null)File.Copy(Path.Combine(cache,digest),input,false);
            else RuntimeSetup.Fetch(Release+(server?"sixm-server-p11.zip":"sixm-mod-p11.zip"),input,token);
            RuntimeSetup.Verify(input,digest);
            string destStage=Path.Combine(stage,"new");
            Directory.CreateDirectory(destStage);
            ExtractFaster(input,destStage,server,token);
            using(LegendsLauncher.LockInstallation(Home)){
                if(!server){
                    if(GameBusy())throw new IOException("Close the game before setting up multiplayer.");
                    if(status!=null)status("Copying verified VODKA components and graphics…");
                    CopyRenderer(destStage,token);
                }
                CheckPackage(destStage,server);
                token.ThrowIfCancellationRequested();
                Directory.Move(destStage,dest);
            }
        }finally{
            try{Plain(stage);Directory.Delete(stage,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    static void CheckPackage(string root,bool server){
        CheckPath(root);
        var files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var row in Manifest("faster.tsv")){
            if(row[0]!=(server?"host":"client"))continue;
            string file=Path.GetFullPath(Path.Combine(root,row[1]));
            CheckPath(file);
            RuntimeSetup.Verify(file,row[2]);
            files.Add(file);
        }
        if(server){
            var cfg=Path.Combine(root,"legend.toml");
            Plain(cfg);
            if(File.ReadAllText(cfg)!=ServerSettings)throw new InvalidDataException("Unexpected host settings. Restore legend.toml before hosting.");
            var resources=Path.Combine(root,"resources");
            CheckProfile(resources);
            foreach(string f in Directory.EnumerateFiles(resources,"*",SearchOption.AllDirectories)){
                string ext=Path.GetExtension(f).ToLowerInvariant();
                if(new[]{".toml",".lua",".luau",".js",".dll"}.Contains(ext)&&!files.Contains(f))
                    throw new InvalidDataException("Unexpected server resource.");
            }
        }else{
            foreach(string rel in new[]{"data","local","mods"})CheckProfile(Path.Combine(root,rel));
            Plain(Path.Combine(root,"cache"));
            Plain(Path.Combine(root,".legends-multiplayer"));
            Plain(Path.Combine(root,Picture));
            RuntimeSetup.Verify(Path.Combine(root,"vodka.exe"),VodkaHash);
            VerifyVodkaShaders(root);
            foreach(var row in Manifest("packages.tsv")){
                if(row[0]!="direct"&&row[0]!="member")continue;
                string f=Path.GetFullPath(Path.Combine(root,row[4]));
                CheckPath(f);RuntimeSetup.Verify(f,row[3]);files.Add(f);
            }
            files.Add(Path.Combine(root,"vodka.exe"));
        }
        foreach(var dir in server?new[]{root}:new[]{root,Path.Combine(root,"mods")}){
            foreach(var f in Directory.EnumerateFiles(dir)){
                var ext=Path.GetExtension(f).ToLowerInvariant();
                if((ext==".asi"||ext==".dll"||ext==".exe")&&!files.Contains(f))
                    throw new InvalidDataException("Unexpected binary in FasterMP. Check "+Path.GetFileName(f)+".");
            }
        }
    }
    internal void CheckFaster(){
        if(!Vodka)return;
        if(PackagePresent(false))CheckPackage(ClientFolder,false);
        if(PackagePresent(true))CheckPackage(ServerFolder,true);
    }
    internal ProcessStartInfo MultiplayerPlan(){
        if(!Vodka)throw new InvalidOperationException("FasterMP requires VODKA.");
        ValidateGame();
        string root=ClientFolder;
        CheckPackage(root,false);
        MirrorGraphics(root);
        string mods=Path.Combine(root,"mods"),local=Path.Combine(root,"local");
        var pin=Path.Combine(local,@"larp\mods-data\sixm\no-update.txt");
        if(!File.Exists(pin))WriteFile(pin,new byte[0]);
        // Start from Story Mode to preserve the console profile and game arguments.
        var plan=LaunchCommand();
        plan.FileName=Path.Combine(root,"vodka.exe");
        plan.WorkingDirectory=root;
        var env=plan.EnvironmentVariables;
        env["LOCALAPPDATA"]=local;
        env["LARP_DATA_DIR"]=Path.Combine(root,"data");
        env["LARP_CACHE_DIR"]=Path.Combine(root,"cache");
        env["LARP_SHADER_REPLACE"]=Path.Combine(root,"shader-replace");
        env["LARP_DLSS_PATH"]=Path.Combine(root,"dlss");
        env["LARP_STREAMLINE_DIR"]=Path.Combine(root,"streamline");
        env["LARP_FSR_PATH"]=Path.Combine(root,"fsr");
        env["LARP_MNK_BINDINGS"]=Path.Combine(root,@"data\bindings.ini");
        env["LARP_GAME_EXE"]=Path.Combine(env["LARP_GAME_DIR"],"game_scarlett_master.exe");
        env["LARP_NO_MODS"]="0";
        env["LARP_MODS_DIR"]=mods;
        env["LARP_MODS_WATCH"]="0";
        env["SIXM_RUNNER"]="vodka";
        env["SIXM_CLIENT_DLL"]=Path.Combine(mods,"sixm.dll");
        env["SIXM_HOST_LOG"]=Path.Combine(local,@"larp\logs\sixm-host.log");
        return plan;
    }
    internal static bool IsHomeNetwork(IPAddress ip){
        if(ip.AddressFamily!=AddressFamily.InterNetwork)return false;
        byte[] x=ip.GetAddressBytes();
        return x[0]==10 || (x[0]==192 && x[1]==168) || (x[0]==172 && x[1]>=16 && x[1]<=31);
    }
    internal static List<string> HomeAddresses(){
        var ips=new List<string>{"127.0.0.1"};
        try{
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
                if(nic.OperationalStatus!=OperationalStatus.Up ||
                   (nic.NetworkInterfaceType!=NetworkInterfaceType.Ethernet && nic.NetworkInterfaceType!=NetworkInterfaceType.Wireless80211))continue;
                var net=nic.GetIPProperties();
                if(!net.GatewayAddresses.Any(g=>g.Address.AddressFamily==AddressFamily.InterNetwork))continue;
                foreach(var a in net.UnicastAddresses)
                    if(IsHomeNetwork(a.Address)&&!ips.Contains(a.Address.ToString()))ips.Add(a.Address.ToString());
            }
        }catch(NetworkInformationException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
        return ips;
    }
    internal ProcessStartInfo HostPlan(string ip){
        if(!Vodka || !HomeAddresses().Contains(ip))throw new InvalidOperationException("Choose this PC or a connected home network.");
        CheckPackage(ServerFolder,true);
        var plan=new ProcessStartInfo(Path.Combine(ServerFolder,"sixm-server.exe"),
            "--config legend.toml --who home --no-open-port --bind "+ip+":30120"){
            WorkingDirectory=ServerFolder,UseShellExecute=false,CreateNoWindow=false,WindowStyle=ProcessWindowStyle.Normal
        };
        StripModeVariables(plan);
        return plan;
    }
    internal void Host(string ip){
        using(LegendsLauncher.LockInstallation(Home)){
            var plan=HostPlan(ip);
            if(!LegendsLauncher.CanLaunch){CheckedPlan=plan;return;}
            var active=Process.GetProcessesByName("sixm-server");
            try{if(active.Length!=0)throw new InvalidOperationException("A server is already running. Use its console or stop it with Ctrl+C.");}
            finally{foreach(var item in active)item.Dispose();}
            using(var socket=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp)){
                socket.ExclusiveAddressUse=true;
                try{socket.Bind(new IPEndPoint(IPAddress.Parse(ip),30120));}
                catch(SocketException){throw new IOException("UDP port 30120 is busy or unavailable. No server started.");}
            }
            using(var proc=Process.Start(plan)){
                if(proc==null||proc.WaitForExit(450))throw new IOException("FasterMP server closed during startup. Check the server files and port.");
            }
        }
    }
}

internal sealed partial class LauncherScreen
{
    void PlayMultiplayer(){
        if(verifying||isBusy||!config.Vodka||edits.Count!=0)return;
        try{
            if(!config.RuntimePresent){InstallSelected();return;}
            if(!VisualCppReady())return;
            if(!config.GamePresent()){PickGame();return;}
            if(!config.PackagePresent(false)){SetupFaster(false);return;}
            config.StartSession(true);
            if(LegendsLauncher.CanLaunch){closingToPlay=true;Window.Close();}
        }catch(Exception ex){Notice(ex.Message,true);}
    }
    void SetupFaster(bool host){
        if(verifying||!config.Vodka||(!host&&isBusy))return;
        var prompt=host?
            "Download the optional FasterMP server from GitHub (about 10 MB)?\n\nSetup leaves it stopped. Hosting defaults to this PC. Anyone who can reach a home network server can join.":
            "Install FasterMP build 196 from GitHub (about 14 MB)?\n\nThis third-party mod runs native code using your account. Install only if you trust the project. Legend copies verified VODKA files, graphics and controls into a separate profile. Your story saves stay in place.\n\nServers you join can see your network address and player name. Choose trusted servers only.";
        if(MessageBox.Show(Window,prompt,"FasterMP  /  Optional setup",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        verifying=true;fasterInstalling=true;download=new CancellationTokenSource();
        var current=config;var token=download.Token;var dispatcher=Window.Dispatcher;
        Notice("Preparing FasterMP…",false);
        Task.Run(delegate{
            string failure=null;
            try{current.InstallFaster(host,msg=>dispatcher.BeginInvoke(new Action(delegate{Notice(msg,false);})),token);}
            catch(Exception ex){failure=token.IsCancellationRequested?"Installation canceled.":ex.Message;}
            dispatcher.BeginInvoke(new Action(delegate{
                verifying=false;fasterInstalling=false;download.Dispose();download=null;
                Notice(failure??(host?"Server installed and stopped. Choose Host Server for options.":"FasterMP installed. Select Multiplayer to play, then press F8 for servers."),failure!=null);
            }));
        });
    }
    bool fasterInstalling;
    void WireMultiplayer(){
        Get<Button>("MultiButton").Click+=delegate{PlayMultiplayer();};
        Get<Button>("HostButton").Click+=delegate{if(!verifying && config.Vodka){if(!config.PackagePresent(true))SetupFaster(true);else OpenHost();}};
        Get<Button>("CancelHost").Click+=delegate{CloseHost();};
        Get<Button>("StartHost").Click+=delegate{
            if(Get<Grid>("HostOverlay").Visibility!=Visibility.Visible)return;
            var choice=Get<ComboBox>("HostScope").SelectedItem as ComboBoxItem;
            if(choice==null)return;
            string ip=(string)choice.Tag;
            try{
                config.Host(ip);CloseHost();
                Notice("Server console opened. Choose Multiplayer, then F8. Stop hosting with Ctrl+C in the server console.",false);
            }catch(Exception ex){Get<TextBlock>("HostMessage").Text=ex.Message;}
        };
        Get<ComboBox>("HostScope").SelectionChanged+=delegate{
            Get<TextBlock>("HostMessage").Text=Get<ComboBox>("HostScope").SelectedIndex<=0
                ?"Only this computer can join. Use Multiplayer, then F8 to find Legends."
                :"Anyone who can reach this address on your network can join. Use a trusted home network only.";
        };
        Window.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Key==Key.Escape && Get<Grid>("HostOverlay").Visibility==Visibility.Visible){CloseHost();e.Handled=true;}
        };
    }
    void OpenHost(){
        if(!config.Vodka||verifying)return;
        var box=Get<ComboBox>("HostScope");
        box.Items.Clear();
        foreach(string ip in LauncherConfig.HomeAddresses())box.Items.Add(
            new ComboBoxItem{Content=(ip=="127.0.0.1"?"This PC only":"Home network")+"    ·    "+ip,Tag=ip});
        box.SelectedIndex=0;
        Get<Grid>("Shell").IsEnabled=false;
        Get<Grid>("HostOverlay").Visibility=Visibility.Visible;
        box.Focus();
    }
    void CloseHost(){
        Get<Grid>("HostOverlay").Visibility=Visibility.Collapsed;
        Get<Grid>("Shell").IsEnabled=true;
        Get<Button>("HostButton").Focus();
    }
    void PaintMultiplayer(bool ready,bool changed){
        var show=config.Vodka?Visibility.Visible:Visibility.Collapsed;
        var mp=Get<Button>("MultiButton");var host=Get<Button>("HostButton");
        mp.Visibility=host.Visibility=show;
        mp.IsEnabled=!verifying&&!isBusy&&!changed;
        mp.ToolTip=changed?"Apply graphics changes before playing multiplayer.":"FasterMP  ·  Separate profile and saves. Press F8 in the game to browse servers.";
        host.IsEnabled=!verifying;
        host.ToolTip=config.PackagePresent(true)?"Choose local or home network hosting.":"Download the optional FasterMP server. Hosting requires a separate confirmation.";
        Get<Button>("PlayButton").ToolTip=config.Vodka?"Install or play VODKA with native mods disabled.":"Your separate LARP City story profile.";
    }
}
