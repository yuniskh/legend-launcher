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
    const string LarpFull="https://git.larpcity.xyz/larpcity/larp/releases/download/v1.3.1/larp-v1.3.1-windows-FULL.zip";
    const long LarpBytes=133940605;
    internal static bool TrustedDownload(string original,Uri uri,bool microsoft){
        if(uri.Scheme!="https" || !uri.IsDefaultPort || uri.UserInfo.Length!=0)return false;
        if(microsoft)return uri.Host=="download.visualstudio.microsoft.com";
        if(original==LarpFull || uri.Host=="git.larpcity.xyz")
            return original==LarpFull && uri.OriginalString==LarpFull;
        return new[]{"github.com","release-assets.githubusercontent.com","objects.githubusercontent.com",
                     "raw.githubusercontent.com","api.nuget.org","globalcdn.nuget.org"}.Contains(uri.Host);
    }
    internal static void Fetch(string url,string target,CancellationToken token,bool microsoft=false){
        var uri=new Uri(url);
        long limit=microsoft?32L*1024*1024:(url==LarpFull?LarpBytes:MaxSize);
        for(int attempt=0;attempt<6;attempt++){
            token.ThrowIfCancellationRequested();
            if(!TrustedDownload(url,uri,microsoft))
                throw new InvalidDataException("Unexpected download location.");
            var request=(HttpWebRequest)WebRequest.Create(uri);
            request.UserAgent="Legend-Launcher/1.6.9";request.Timeout=60000;request.ReadWriteTimeout=90000;
            request.AllowAutoRedirect=false;
            using(token.Register(request.Abort))
            using(var response=(HttpWebResponse)request.GetResponse()){
                if((int)response.StatusCode>=300 && (int)response.StatusCode<400){
                    if(url==LarpFull)throw new InvalidDataException("Unexpected LARP City redirect. No files installed.");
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
    // Import only data, never code or caches. The destination is a private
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
            foreach(var child in Directory.EnumerateFileSystemEntries(src))
                CopyProfileItem(child,Path.Combine(dst,Path.GetFileName(child)),token,depth+1);
            return;
        }
        string ext=Path.GetExtension(src).ToLowerInvariant();
        if(ext!="" && ext!=".ini" && ext!=".xml" && ext!=".sav" && ext!=".bak")return;
        using(var input=new FileStream(src,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var output=new FileStream(dst,FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(output);
    }
    static void ImportProfile(string previous,string root,CancellationToken token){
        PlainPath(previous);
        string exe=Path.Combine(previous,"vodka.exe");
        PlainPath(exe);
        string prior=Digest(exe);
        if(prior!="185F9C0A669D08FD0C0A15D0C1CEE5BC3661D1EEAE5AAADB870FB01C43A14185" &&
           prior!="A9E9DE63B5BA54604B1FAD86ADB5F776DAC4CED64834AC7D458F73F0EDE126BE" &&
           prior!="515E2AF1BBC04FD883DA3E09D1CADDBEEA08D98D00512F2847443D778A55262D" &&
           prior!="B5D150E3F97633A6B64A05BA97E9824BAB82CC91BC17BD7743F9A9AC42DFCDCB" &&
           prior!="BEEED5C182CEB16B501BD7661A7FD0D35A83AB5BC13F46F888CE18E9DFB32D6F" &&
           prior!="F2B06D8BCC588EC130666E1B19244B726EBD2D172A4820AAA7F4288450E1C41D")
            throw new InvalidDataException("Previous VODKA executable failed the SHA-256 check. No profile was imported.");
        var data=Path.Combine(previous,"data");
        PlainPath(data);
        PlainPath(Path.Combine(data,"7952987A"));
        foreach(var item in new[]{"bindings.ini","7952987A/settings.ini","7952987A/saves","7952987A/storage"}){
            string src=Path.Combine(data,item);
            if(File.Exists(src)||Directory.Exists(src))
                CopyProfileItem(src,Child(root,"data/"+item),token,0);
        }
    }
    // The test harness can supply a local cache by digest. Every input, even
    // a cached one, must match the embedded pin before it is opened.
    internal static string Install(string home,bool vodka,Action<string> status,CancellationToken token,string cache=null,string previous=null){
        return InstallCore(home,vodka,status,token,cache,previous,null);
    }
    internal static string InstallLarpZip(string home,string archive,Action<string> status,CancellationToken token){
        if(String.IsNullOrWhiteSpace(archive) || !Path.IsPathRooted(archive) || new Uri(archive).IsUnc)
            throw new InvalidDataException("Choose a local LARP City ZIP.");
        return InstallCore(home,false,status,token,null,null,archive);
    }
    static string InstallCore(string home,bool vodka,Action<string> status,CancellationToken token,string cache,string previous,string archive){
        string dest=Path.Combine(home,vodka?"VODKA-0.8.1":"Runtime");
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
                                if(input.Length!=LarpBytes)throw new InvalidDataException("Select the original LARP City 1.3.1 Windows NVIDIA FULL ZIP.");
                                using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                                    input.CopyTo(output);
                            }
                        }else if(cache==null)Fetch(src,file,token);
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
                if(vodka && previous!=null){
                    if(check.GameBusy())throw new IOException("Close the game before importing settings and saves.");
                    ImportProfile(previous,root,token);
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
        btn.Visibility=config.RuntimePresent&&!fasterInstalling?Visibility.Collapsed:Visibility.Visible;
        btn.IsEnabled=download!=null || (!isBusy&&!verifying);
        btn.Content=download!=null?"Cancel":"Install";
        if(!config.RuntimePresent && !fasterInstalling){
            Get<TextBlock>("PlayLabel").Text=download!=null?"Installing…":"Install "+config.ShortName;
            System.Windows.Automation.AutomationProperties.SetName(Get<Button>("PlayButton"),Get<TextBlock>("PlayLabel").Text);
        }
    }
    void InstallSelected(bool fromZip=false){
        if(download!=null){download.Cancel();return;}
        if(isBusy||verifying||config.RuntimePresent)return;
        if(edits.Count!=0){Notice("Apply or discard your edits first.",true);return;}
        bool vodka=config.Vodka;
        string archive=null;
        if(fromZip){
            if(vodka)return;
            var picker=new Microsoft.Win32.OpenFileDialog{
                Title="Install LARP City 1.3.1 from the original Windows NVIDIA FULL ZIP",
                Filter="ZIP files (*.zip)|*.zip",CheckFileExists=true,Multiselect=false
            };
            if(picker.ShowDialog(Window)!=true)return;
            archive=picker.FileName;
        }
        string blurb=vodka?"VODKA 0.8.1 and its Microsoft, SDL, NVIDIA and AMD graphics components":"LARP City 1.3.1, NVIDIA Windows package";
        string note="Download "+blurb+" from upstream publishers?\n\nLegend verifies SHA-256 hashes and installs in your local app data. Each runtime keeps separate saves. You can also choose an existing folder.\n\nOnly install software you trust.";
        if(fromZip)note="Install LARP City 1.3.1 from this ZIP?"+Environment.NewLine+archive+
            "\n\nLegend checks the original archive's SHA-256 before extraction. Your VODKA setup stays separate.";
        if(MessageBox.Show(Window,note,"Install "+config.ShortName,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        string home=config.Home;
        string previous=vodka?LauncherConfig.PreviousVodka(home):null;
        if(previous!=null){
            var answer=MessageBox.Show(Window,
                "Copy saves, settings and bindings from your previous VODKA installation?\n\n"+previous+
                "\n\nYes copies your profile into the new folder. No starts with a clean profile. The old folder stays intact.",
                "Upgrade to VODKA 0.8.1",MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Cancel);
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
                target=fromZip?RuntimeSetup.InstallLarpZip(home,archive,report,token):
                    RuntimeSetup.Install(home,vodka,report,token,null,previous);
            }catch(WebException e){
                failure=token.IsCancellationRequested?"Installation canceled.":
                    (vodka?e.Message:"Download unavailable. If you have the original LARP City 1.3.1 FULL archive, select Use ZIP.");
            }catch(Exception e){failure=token.IsCancellationRequested?"Installation canceled.":e.Message;}
            ui.BeginInvoke(new Action(delegate{
                verifying=false;download.Dispose();download=null;
                if(failure!=null){Notice(failure,true);return;}
                SelectRuntime(vodka,target);
                if(!error && config.RuntimePresent && config.Root==target && VisualCppReady())
                    Notice(config.ShortName+" installed. Review settings before playing.",false);
            }));
        });
    }
}
