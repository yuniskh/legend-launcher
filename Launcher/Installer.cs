using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

// Both runtime packages are extracted without executing code. The optional
// Microsoft Visual C++ prerequisite uses a separate, signed installer.
internal static class RuntimeSetup {
    const long MaxSize=768L*1024*1024;
    internal static string Digest(string path){
        using(var input=File.OpenRead(path))
        using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","");
    }
    internal static void Verify(string path,string sha256){
        if(Digest(path)!=sha256)throw new InvalidDataException("SHA-256 mismatch. Installation stopped.");
    }
    internal static string Child(string root,string name){
        if(String.IsNullOrEmpty(name) || Path.IsPathRooted(name) || name.IndexOfAny(new[]{':','\\'})>=0 ||
           name.Split('/').Any(v=>v.Length==0 || v.TrimEnd(' ','.')!=v || v.IndexOfAny(Path.GetInvalidFileNameChars())>=0))
            throw new InvalidDataException("Unsafe archive path.");
        string prefix=Path.GetFullPath(root).TrimEnd('\\')+"\\";
        string file=Path.GetFullPath(Path.Combine(prefix,name));
        if(!file.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Archive outside destination.");
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        return file;
    }
    // The pinned Windows package is served directly. Do not extend this
    // exception to arbitrary paths, other packages or redirect targets.
    const string LarpFull="https://git.larpcity.xyz/larpcity/larp/releases/download/v1.4-rc.2/larp-v1.4-rc.2-windows-FULL.zip";
    const string LarpArchive="https://lucia.st/releases/git.larpcity.xyz--larpcity--larp/v1.4-rc.2/larp-v1.4-rc.2-windows-FULL.zip";
    const long LarpBytes=141559351;
    static bool LarpPackage(string url){return url==LarpFull || url==LarpArchive;}
    internal static bool TrustedDownload(string original,Uri uri,bool microsoft){
        if(uri.Scheme!="https" || !uri.IsDefaultPort || uri.UserInfo.Length!=0)return false;
        if(microsoft)return uri.Host=="download.visualstudio.microsoft.com";
        if(LarpPackage(original) || uri.Host=="git.larpcity.xyz" || uri.Host=="lucia.st")
            return LarpPackage(original) && uri.OriginalString==original;
        return new[]{"github.com","release-assets.githubusercontent.com","objects.githubusercontent.com",
                     "raw.githubusercontent.com","api.nuget.org","globalcdn.nuget.org"}.Contains(uri.Host);
    }
    internal static void Fetch(string url,string target,CancellationToken token,bool microsoft=false){
        var uri=new Uri(url);
        long limit=microsoft?32L*1024*1024:(LarpPackage(url)?LarpBytes:MaxSize);
        for(int attempt=0;attempt<6;attempt++){
            token.ThrowIfCancellationRequested();
            if(!TrustedDownload(url,uri,microsoft))
                throw new InvalidDataException("Unexpected download location.");
            var request=(HttpWebRequest)WebRequest.Create(uri);
            request.UserAgent="Legend-Launcher/1.6.11";request.Timeout=60000;request.ReadWriteTimeout=90000;
            request.AllowAutoRedirect=false;
            using(token.Register(request.Abort))
            using(var response=(HttpWebResponse)request.GetResponse()){
                if((int)response.StatusCode>=300 && (int)response.StatusCode<400){
                    if(LarpPackage(url))throw new InvalidDataException("Unexpected LARP City redirect. No files installed.");
                    uri=new Uri(uri,response.Headers["Location"]);continue;
                }
                if(response.StatusCode!=HttpStatusCode.OK||response.ContentLength>limit)
                    throw new IOException("Unexpected response from "+uri.Host);
                using(Stream input=response.GetResponseStream())
                using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    byte[] buffer=new byte[131072]; int n;
                    while((n=input.Read(buffer,0,buffer.Length))!=0){
                        token.ThrowIfCancellationRequested();
                        if(output.Position+n>limit)throw new IOException("Download exceeds size limit.");
                        output.Write(buffer,0,n);
                    }
                }
                return;
            }
        }
        throw new IOException("Download redirected too many times.");
    }
    static void ExtractRuntime(string zipFile,string root,bool vodka,CancellationToken token){
        long expanded=0;
        using(var zip=ZipFile.OpenRead(zipFile)){
            foreach(var e in zip.Entries){
                token.ThrowIfCancellationRequested();
                if(e.Name.Length==0)continue;
                string name=e.FullName;
                if(!vodka){
                    if(!name.StartsWith("Larp/",StringComparison.Ordinal))throw new InvalidDataException("Unexpected package layout.");
                    name=name.Substring(5);
                }
                // Use only the rendering package, shaders, licenses and documentation.
                if(vodka){
                    if(name!="vodka.exe" && name!="LICENSE" && name!="README.md" && name!="CHANGELOG.md"
                        && !name.StartsWith("shader-replace/") && !name.StartsWith("licenses/"))continue;
                }else{
                    if(name!="bin/larp.exe" && name!="options.ini" && !name.StartsWith("bin/shader-replace/")
                       && !(name.StartsWith("bin/")&&name.EndsWith(".dll")) && !name.EndsWith(".txt") && !name.EndsWith(".md"))continue;
                }
                expanded+=e.Length;
                if(expanded>MaxSize)throw new InvalidDataException("Archive exceeds size limit.");
                e.ExtractToFile(Child(root,name),false);
            }
        }
    }
    // Profile imports copy only data, never code or caches. The destination is a private
    // staging folder. Publish it only after the entire import succeeds.
    static void PlainPath(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Linked data found. Use a local copy before importing.");
    }
    static void CopyProfileItem(string src,string dst,CancellationToken token,int depth){
        token.ThrowIfCancellationRequested();
        PlainPath(src);
        if(Directory.Exists(src)){
            if(depth>12)throw new IOException("Unexpected save directory depth.");
            Directory.CreateDirectory(dst);
            foreach(var child in Directory.EnumerateFileSystemEntries(src)){
                string name=Path.GetFileName(child);
                if(ExcludeProfileItem(name))continue;
                CopyProfileItem(child,Child(dst,name),token,depth+1);
            }
            Directory.SetLastWriteTimeUtc(dst,Directory.GetLastWriteTimeUtc(src));
            return;
        }
        string ext=Path.GetExtension(src).ToLowerInvariant();
        if(ext!="" && ext!=".ini" && ext!=".xml" && ext!=".sav" && ext!=".bak" && ext!=".dat")return;
        using(var input=new FileStream(src,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var output=new FileStream(dst,FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(output);
        // Continue and slot previews use write times. Preserve the original ordering.
        File.SetLastWriteTimeUtc(dst,File.GetLastWriteTimeUtc(src));
    }
    const string Vodka081="F48D913F99A127C7F398F8F8F375A77FC6ED1D9192754C05B188052CDEFDA0A5";
    static string VerifyPreviousVodka(string previous){
        previous=LocalProfileDirectory(previous);
        if(File.Exists(Path.Combine(previous,".legends-multiplayer")) ||
           File.Exists(Path.Combine(previous,@"mods\sixm_host.dll")) ||
           File.Exists(Path.Combine(previous,@"mods\sixm.dll")))
            throw new InvalidDataException("Select a VODKA story profile. FasterMP saves must remain separate.");
        string exe=Path.Combine(previous,"vodka.exe");
        PlainPath(exe);
        string prior=Digest(exe);
        if(prior!=Vodka081 &&
           prior!="185F9C0A669D08FD0C0A15D0C1CEE5BC3661D1EEAE5AAADB870FB01C43A14185" &&
           prior!="A9E9DE63B5BA54604B1FAD86ADB5F776DAC4CED64834AC7D458F73F0EDE126BE" &&
           prior!="515E2AF1BBC04FD883DA3E09D1CADDBEEA08D98D00512F2847443D778A55262D" &&
           prior!="B5D150E3F97633A6B64A05BA97E9824BAB82CC91BC17BD7743F9A9AC42DFCDCB" &&
           prior!="BEEED5C182CEB16B501BD7661A7FD0D35A83AB5BC13F46F888CE18E9DFB32D6F" &&
           prior!="F2B06D8BCC588EC130666E1B19244B726EBD2D172A4820AAA7F4288450E1C41D")
            throw new InvalidDataException("Previous VODKA executable failed the SHA-256 check. No profile was imported.");
        return prior;
    }
    static string ImportProfile(string previous,string root,CancellationToken token){
        token.ThrowIfCancellationRequested();
        string prior=VerifyPreviousVodka(previous);
        previous=LocalProfileDirectory(previous);
        root=LocalProfileDirectory(root);
        if((root+"\\").StartsWith(previous+"\\",StringComparison.OrdinalIgnoreCase) ||
           (previous+"\\").StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Use separate folders for the old and new profiles.");
        var data=Path.Combine(previous,"data");
        PlainPath(data);
        PlainPath(Path.Combine(data,"7952987A"));
        foreach(var item in new[]{"bindings.ini","7952987A/settings.ini","7952987A/menu_style.ini","7952987A/saves","7952987A/storage"}){
            string src=Path.Combine(data,item);
            if(!File.Exists(src)&&!Directory.Exists(src))continue;
            if(item.EndsWith(".ini",StringComparison.Ordinal)!=File.Exists(src))
                throw new InvalidDataException("Unexpected VODKA profile layout. Nothing was imported.");
            CopyProfileItem(src,Child(root,"data/"+item),token,0);
        }
        return prior;
    }
    // The 0.8.1 cache also contains game images, data and driver-specific
    // pipeline blobs. Only offer the separate shader translation cache.
    internal static bool OfferShaders(string previous){
        return VerifyPreviousVodka(previous)==Vodka081 && Directory.Exists(Path.Combine(previous,@"cache\shaders"));
    }
    static bool TryCopyShaders(string previous,string stage,string root,CancellationToken token,Action<string> status){
        try{
            var source=LocalProfileDirectory(Path.Combine(previous,@"cache\shaders"));
            var scratch=Path.Combine(stage,"shader-import");
            var entryName=new System.Text.RegularExpressions.Regex(@"\A[0-9a-f]{62}\z");
            long budget=Math.Min(12L<<30,new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace-(1L<<30));
            int copied=0;
            foreach(var bucket in Directory.EnumerateDirectories(source)){
                token.ThrowIfCancellationRequested();
                string prefix=Path.GetFileName(bucket);
                if(!System.Text.RegularExpressions.Regex.IsMatch(prefix,@"\A[0-9a-f]{2}\z"))continue;
                PlainPath(bucket);
                foreach(var path in Directory.EnumerateFiles(bucket)){
                    token.ThrowIfCancellationRequested();
                    string name=Path.GetFileName(path);
                    if(!entryName.IsMatch(name))continue;
                    PlainPath(path);
                    using(var input=new BinaryReader(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))){
                        // Screen for the VSH5 header and a DXBC container. The renderer
                        // independently validates each entry against its translation key.
                        long size=input.BaseStream.Length;
                        if(size<80 || size>(16L<<20) || input.ReadUInt32()!=0x35485356 || input.ReadUInt32()>7)continue;
                        uint payload=input.ReadUInt32();
                        if(payload<32 || payload>size-44 || input.ReadUInt32()!=0x43425844)continue;
                        if((budget-=size)<0 || copied>=500000)return false;
                        input.BaseStream.Position=0;
                        using(var output=new FileStream(Child(scratch,prefix+"/"+name),FileMode.CreateNew,FileAccess.Write,FileShare.None))
                            input.BaseStream.CopyTo(output);
                    }
                    if(++copied%4096==0 && status!=null)status("Copying compatible shaders… "+copied);
                }
            }
            token.ThrowIfCancellationRequested();
            if(copied==0)return false;
            // Publish once, or let InstallCore discard all scratch files.
            Directory.Move(scratch,Path.Combine(root,@"cache\shaders"));
            return true;
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidDataException){}
         catch(ArgumentException){}catch(NotSupportedException){}
        return false;
    }
    static bool ExcludeProfileItem(string name){
        switch(name.ToLowerInvariant()){
            case "telemetrycache.dat": case "cache": case "logs": case "tmp": case "temp":
            case "scripts": case "bin": case "mods": case "shader-replace": return true;
        }
        return name.StartsWith(".",StringComparison.Ordinal) || name.EndsWith(".tmp",StringComparison.OrdinalIgnoreCase);
    }
    // The old selector is user-editable. Check each ancestor before walking
    // into it, including the home that holds the selector itself.
    static string LocalProfileDirectory(string path){
        if(String.IsNullOrWhiteSpace(path) || !System.Text.RegularExpressions.Regex.IsMatch(path,@"^[A-Za-z]:[\\/]") ||
           path.IndexOf(':',2)>=0 || path.Any(Char.IsControl))
            throw new InvalidDataException("Choose a local profile folder.");
        string full=Path.GetFullPath(path).TrimEnd('\\');
        if(full.Length<=3 || new DriveInfo(full.Substring(0,3)).DriveType==DriveType.Network)
            throw new InvalidDataException("Choose a local profile folder.");
        string current=Path.GetPathRoot(full);
        foreach(string part in full.Substring(current.Length).Split('\\')){
            current=Path.Combine(current,part);
            PlainPath(current);
        }
        return full;
    }
    static string VerifyPreviousLarp(string path){
        string folder=LocalProfileDirectory(path);
        PlainPath(Path.Combine(folder,"bin"));
        string exe=Path.Combine(folder,@"bin\larp.exe");
        PlainPath(exe);
        Verify(exe,"8E0461E4868939D031B71E47AA9490D1A5B1C22535F41941280DB9664EA2DA96");
        PlainPath(Path.Combine(folder,"data"));
        PlainPath(Path.Combine(folder,@"data\7952987A"));
        return folder;
    }
    internal static string PreviousLarp(string home){
        // A missing, stale or untrusted selector must not block a clean install.
        foreach(string name in new[]{"larp-runtime.txt","Runtime"}){
            try{
                string path=Path.Combine(LocalProfileDirectory(home),name);
                if(name=="larp-runtime.txt"){
                    PlainPath(path);
                    if(new FileInfo(path).Length>8192)continue;
                    path=File.ReadAllText(path).Trim();
                }
                return VerifyPreviousLarp(path);
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidDataException){}
             catch(ArgumentException){}catch(NotSupportedException){}
        }
        return null;
    }
    static void ImportLarpProfile(string previous,string root,CancellationToken token){
        token.ThrowIfCancellationRequested();
        previous=VerifyPreviousLarp(previous);
        root=LocalProfileDirectory(root);
        if((root+"\\").StartsWith(previous+"\\",StringComparison.OrdinalIgnoreCase) ||
           (previous+"\\").StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Use separate folders for the old and new profiles.");
        string data=Path.Combine(previous,"data");
        foreach(string item in new[]{"bindings.ini","7952987A/settings.ini","7952987A/menu_style.ini",
                                     "7952987A/saves","7952987A/storage"}){
            string src=Path.Combine(data,item);
            if(item.EndsWith(".ini",StringComparison.Ordinal)?File.Exists(src):Directory.Exists(src))
                CopyProfileItem(src,Child(root,"data/"+item),token,0);
        }
        // Keep the new package's options template. Transfer only understood
        // values, never a previous launch script or environment overrides.
        string options=Path.Combine(previous,"options.ini");
        if(!File.Exists(options))return;
        PlainPath(options);
        if(new FileInfo(options).Length>65536)throw new InvalidDataException("Unexpected LARP City options file size.");
        string staged=Child(root,"options.ini");
        if(File.Exists(staged))PlainPath(staged);
        var source=new IniText(options,"");
        var target=new IniText(staged,"");
        var rate=new Setting{Section="",Key="frame_rate",Fallback=""};
        var budget=new Setting{Section="",Key="stream_budget",Fallback=""};
        string fps=source.Get(rate),mb=source.Get(budget);
        if(fps=="30" || fps=="40" || fps=="60")target.Set(rate,fps);
        if(Setting.Same(mb,"default") || System.Text.RegularExpressions.Regex.IsMatch(mb,@"^[1-9][0-9]{0,6}$"))
            target.Set(budget,mb);
        token.ThrowIfCancellationRequested();
        File.WriteAllBytes(staged,target.Bytes());
    }
    // The test harness can supply a local cache by digest. Every input, even
    // a cached one, must match the embedded pin before it is opened.
    internal static string Install(string home,bool vodka,Action<string> status,CancellationToken token,string cache=null,string previous=null){
        return InstallCore(home,vodka,status,token,cache,previous,null);
    }
    internal static string InstallVodkaWithShaders(string home,Action<string> status,CancellationToken token,string cache,string previous,Action<bool> result){
        return InstallCore(home,true,status,token,cache,previous,null,false,result);
    }
    internal static string InstallLarpZip(string home,string archive,Action<string> status,CancellationToken token){
        return InstallLarpFromFile(home,archive,status,token,null);
    }
    internal static string InstallLarpFromFile(string home,string archive,Action<string> status,CancellationToken token,string previous){
        if(String.IsNullOrWhiteSpace(archive) || !Path.IsPathRooted(archive) || new Uri(archive).IsUnc)
            throw new InvalidDataException("Choose a local LARP City ZIP.");
        return InstallCore(home,false,status,token,null,previous,archive);
    }
    internal static string InstallLarpArchive(string home,Action<string> status,CancellationToken token,string previous){
        return InstallCore(home,false,status,token,null,previous,null,true);
    }
    static string InstallCore(string home,bool vodka,Action<string> status,CancellationToken token,string cache,string previous,string archive,bool useMirror=false,Action<bool> shaderResult=null){
        // VODKA is local-only. The offline setup tests supply a pinned package cache.
        if(vodka && String.IsNullOrWhiteSpace(cache))
            throw new InvalidOperationException("Choose an existing VODKA 0.9.0 folder containing vodka.exe.");
        string dest=Path.Combine(home,vodka?"VODKA-0.9.0":"LARP-1.4-rc.2");
        if(Directory.Exists(dest)||File.Exists(dest))throw new IOException("Existing folder preserved. Choose the runtime folder or move your old installation first.");
        string stage=Path.Combine(home,"setup-"+Guid.NewGuid().ToString("N").Substring(0,16));
        if(Directory.Exists(stage))throw new IOException("Setup folder already exists.");
        string root=Path.Combine(stage,"new");
        var packages=new Dictionary<string,string>();
        Directory.CreateDirectory(root);
        try{
            using(var stream=LegendsLauncher.Resource("packages.tsv"))
            using(var manifest=new StreamReader(stream)){
                string line;
                while((line=manifest.ReadLine())!=null){
                    token.ThrowIfCancellationRequested();
                    if(line.Length==0)continue;
                    var parts=line.Split('\t');string kind=parts[0],key=parts[1],src=parts[2],digest=parts[3];
                    if(kind=="runtime" ? key!=(vodka?"VODKA":"LARP") : !vodka)continue;
                    if(kind=="member"){
                        using(var zip=ZipFile.OpenRead(packages[key])){
                            var entry=zip.GetEntry(src);
                            if(entry==null||entry.Length>MaxSize)throw new InvalidDataException("Unexpected "+key+" package.");
                            string file=Child(root,parts[4]);
                            entry.ExtractToFile(file,false);Verify(file,digest);
                        }
                    }else{
                        if(!vodka && src!=LarpFull)throw new InvalidDataException("Unexpected LARP City package.");
                        if(status!=null)status(archive==null?"Downloading and verifying "+key+"…":"Checking LARP City ZIP…");
                        string file=Path.Combine(stage,digest);
                        if(archive!=null){
                            PlainPath(archive);
                            using(var input=new FileStream(archive,FileMode.Open,FileAccess.Read,FileShare.Read)){
                                if(input.Length!=LarpBytes)throw new InvalidDataException("Select the original LARP City 1.4 RC2 Windows NVIDIA FULL ZIP.");
                                using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                                    input.CopyTo(output);
                            }
                        }else if(cache==null)Fetch(useMirror && !vodka?LarpArchive:src,file,token);
                        else File.Copy(Path.Combine(cache,digest),file,false);
                        token.ThrowIfCancellationRequested();
                        Verify(file,digest);
                        if(kind=="runtime")ExtractRuntime(file,root,vodka,token);
                        else if(kind=="direct")File.Move(file,Child(root,parts[4]));
                        else if(kind=="archive")packages.Add(key,file);
                        else throw new InvalidDataException("Unknown package type.");
                    }
                }
            }
            token.ThrowIfCancellationRequested();
            if(vodka)File.WriteAllText(Path.Combine(root,"vodka-portable.txt"),"");
            var check=new LauncherConfig(home,root,vodka);
            check.VerifyBase();
            Directory.CreateDirectory(Path.Combine(root,"cache"));
            using(LegendsLauncher.LockInstallation(home)){
                if(previous!=null){
                    if(check.GameBusy())throw new IOException("Close the game before importing settings and saves.");
                    if(vodka){
                        string prior=ImportProfile(previous,root,token);
                        if(prior==Vodka081 && shaderResult!=null){
                            if(status!=null)status("Checking the previous shader cache…");
                            shaderResult(TryCopyShaders(previous,stage,root,token,status));
                        }
                    }
                    else {
                        ImportLarpProfile(previous,root,token);
                        string oldPrefs=Path.Combine(home,"larp.ini");
                        if(File.Exists(oldPrefs)){
                            PlainPath(oldPrefs);
                            if(new FileInfo(oldPrefs).Length>65536)throw new InvalidDataException("Unexpected LARP City preference size.");
                            string console=new IniText(oldPrefs,"").Get(new Setting{Key="console_mode",Section="launcher",Fallback=""});
                            if(console=="x" || console=="s")File.WriteAllText(Child(root,"legend-rc2.ini"),"[launcher]\r\nconsole_mode = "+console+"\r\n");
                        }
                    }
                }
                string settings=Child(root,"data/7952987A/settings.ini");
                if(!File.Exists(settings))File.WriteAllText(settings,"[picture]\r\n");
                token.ThrowIfCancellationRequested();
                Directory.Move(root,dest);
            }
            return dest;
        }finally{
            // A generated, private staging path only. Never clean up an install.
            try{Directory.Delete(stage,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}

internal sealed partial class LauncherScreen {
    CancellationTokenSource download;
    partial void ConfigureInstaller(){
        Get<Button>("LarpZipButton").Click+=delegate{InstallSelected(true);};
        Get<Button>("InstallButton").Click+=delegate{InstallSelected();};
    }
    partial void RefreshInstaller(){
        var local=Get<Button>("LarpZipButton");
        local.Visibility=!config.Vodka&&!config.RuntimePresent?Visibility.Visible:Visibility.Collapsed;
        local.IsEnabled=!isBusy&&!verifying&&download==null;
        var btn=Get<Button>("InstallButton");
        btn.Visibility=(!config.Vodka && !config.RuntimePresent)?Visibility.Visible:Visibility.Collapsed;
        btn.IsEnabled=download!=null || (!isBusy&&!verifying);
        btn.Content=download!=null?"Cancel":"Install";
        if(!config.RuntimePresent){
            Get<TextBlock>("PlayLabel").Text=config.Vodka?"Choose VODKA folder":download!=null?"Installing…":"Install "+config.ShortName;
            System.Windows.Automation.AutomationProperties.SetName(Get<Button>("PlayButton"),Get<TextBlock>("PlayLabel").Text);
        }
    }
    void InstallSelected(bool fromZip=false){
        if(download!=null){download.Cancel();return;}
        if(isBusy||verifying||config.RuntimePresent)return;
        if(edits.Count!=0){Notice("Apply or discard your edits first.",true);return;}
        // Both Story Mode and Multiplayer reach this handler on a fresh setup.
        if(config.Vodka){PickRuntime();return;}
        string archive=null;
        if(fromZip){
            var picker=new Microsoft.Win32.OpenFileDialog{
                Title="Install LARP City 1.4 RC2 from the original Windows NVIDIA FULL ZIP",
                Filter="ZIP files (*.zip)|*.zip",CheckFileExists=true,Multiselect=false
            };
            if(picker.ShowDialog(Window)!=true)return;
            archive=picker.FileName;
        }
        string note="Download LARP City 1.4 RC2 for Windows with NVIDIA graphics?\n\nLegend verifies the SHA-256 checksum and installs in your local app data. Each runtime keeps separate saves. You can also choose an existing folder.\n\nOnly install software you trust.";
        if(fromZip)note="Install LARP City 1.4 RC2 from this ZIP?"+Environment.NewLine+archive+
            "\n\nLegend checks the original archive's SHA-256 before extraction. Your VODKA setup stays separate.";
        if(MessageBox.Show(Window,note,"Install "+config.ShortName,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        string home=config.Home;
        string previous=RuntimeSetup.PreviousLarp(home);
        if(previous!=null){
            var answer=MessageBox.Show(Window,
                "Copy your LARP City 1.3.1 saves and settings into RC2? The new shader cache starts empty.\n\n"+previous+
                "\n\nYes copies your profile into the new folder. No starts with a clean profile. The old folder stays intact.",
                "Set up LARP City 1.4 RC2",MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Cancel);
            if(answer==MessageBoxResult.Cancel)return;
            if(answer!=MessageBoxResult.Yes)previous=null;
        }
        verifying=true;download=new CancellationTokenSource();
        var token=download.Token;var ui=Window.Dispatcher;
        Notice("Preparing "+config.ShortName+"…",false);
        Task.Run(delegate{
            string target=null,failure=null;
            try{
                Action<string> report=msg=>ui.BeginInvoke(new Action(delegate{Notice(msg,false);}));
                try{
                    target=fromZip?RuntimeSetup.InstallLarpFromFile(home,archive,report,token,previous):
                        RuntimeSetup.Install(home,false,report,token,null,previous);
                }catch(WebException){
                    if(fromZip || token.IsCancellationRequested)throw;
                    // Only offer a second source on a connection failure. Never
                    // retry a failed integrity check or follow a redirect.
                    bool agreed=ui.Invoke(new Func<bool>(delegate{
                        return !token.IsCancellationRequested && MessageBox.Show(Window,
                            "The LARP City release server is unavailable. Try the third-party archive at lucia.st?\n\nLegend will only accept the exact RC2 Windows package matching the publisher’s SHA-256. Choose No to stop and use your own ZIP instead.",
                            "Alternate RC2 download",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
                    }));
                    if(!agreed)throw;
                    token.ThrowIfCancellationRequested();
                    target=RuntimeSetup.InstallLarpArchive(home,report,token,previous);
                }
            }catch(WebException){
                failure=token.IsCancellationRequested?"Installation canceled.":
                    "Download unavailable. Use ZIP accepts the original RC2 Windows NVIDIA FULL archive.";
            }catch(Exception e){failure=token.IsCancellationRequested?"Installation canceled.":e.Message;}
            ui.BeginInvoke(new Action(delegate{
                verifying=false;download.Dispose();download=null;
                if(failure!=null){Notice(failure,true);return;}
                SelectRuntime(false,target);
                if(!error && config.RuntimePresent && config.Root==target && VisualCppReady())
                    Notice(config.ShortName+" installed. Review settings before playing.",false);
            }));
        });
    }
}
