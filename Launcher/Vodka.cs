using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

internal sealed partial class LauncherConfig {
    const string VodkaHash="815B6AB5012F08F1CB6D917CE56204DA7303AA794B2C5EF74B22354AB74ECB87";

    // Relative names and file hashes from the NVIDIA Windows FULL archive.
    // Only immutable runtime files are checked. User data and caches are separate.
    internal const string LarpExeHash="37D4ADB13E9627A1068AED18F49B8676E58EC50B3152228C308A92DE8FA897D2";
    static void CheckLarpTree(string folder,string prefix,bool shaders,
            System.Collections.Generic.SortedDictionary<string,string> paths,int depth){
        if(depth>5 || !Directory.Exists(folder) || (File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("Unexpected LARP City folder. Check the RC2 installation.");
        foreach(string item in Directory.EnumerateFileSystemEntries(folder)){
            string leaf=Path.GetFileName(item).ToLowerInvariant();
            var attr=File.GetAttributes(item);
            if((attr&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked files are not supported in the RC2 runtime.");
            if((attr&FileAttributes.Directory)!=0){
                if(shaders)CheckLarpTree(item,prefix+leaf+"/",true,paths,depth+1);
                continue;
            }
            if(leaf=="desktop.ini" || leaf=="thumbs.db" || (!shaders && !leaf.EndsWith(".dll",StringComparison.Ordinal)))continue;
            if(paths.Count>310 || paths.ContainsKey(prefix+leaf))
                throw new InvalidDataException("Unexpected files in LARP City RC2.");
            paths.Add(prefix+leaf,item);
        }
    }
    static void VerifyLarpManifest(System.Collections.Generic.SortedDictionary<string,string> paths,int count,string expected,string error){
        if(paths.Count!=count)throw new InvalidDataException(error);
        using(var sha=SHA256.Create()){
            var manifest=new StringBuilder();
            foreach(var item in paths){
                using(var src=File.OpenRead(item.Value))
                    manifest.Append(item.Key).Append('|').Append(BitConverter.ToString(sha.ComputeHash(src)).Replace("-","")).Append('\n');
            }
            if(BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(manifest.ToString()))).Replace("-","")!=expected)
                throw new InvalidDataException(error);
        }
    }
    internal static void VerifyLarpFiles(string root){
        string bin=Path.Combine(root,"bin");
        var files=new System.Collections.Generic.SortedDictionary<string,string>(StringComparer.Ordinal);
        foreach(string dir in new[]{"","D3D12","dlss","fsr","sdl","streamline"})
            CheckLarpTree(Path.Combine(bin,dir),dir.Length==0?"":dir.ToLowerInvariant()+"/",false,files,0);
        VerifyLarpManifest(files,17,"214BB8DEE0C1B7CD4FBAEFAD7B5BC6E4DAC26120A9A358D35D4F5668DB57EA38",
            "Missing or changed RC2 graphics or controller DLL. Restore the original Windows NVIDIA FULL package.");
        files.Clear();
        CheckLarpTree(Path.Combine(bin,"shader-replace"),"shader-replace/",true,files,0);
        VerifyLarpManifest(files,310,"1F992FFB6E6CA4BE863C3C8A63AFA52C10F62C81E5A6813EAFD05E69EB0763F9",
            "Missing or changed RC2 shader pack. Restore the original Windows NVIDIA FULL package.");
    }

    internal readonly bool Vodka;
    internal string ShortName {get{return Vodka?"VODKA":"LARP City";}}
    internal string RuntimeName {get{return Vodka?"VODKA 0.9.0":"LARP City 1.4 RC2";}}
    internal string RuntimeExe {get{return Path.Combine(Root,Executable(Vodka));}}
    internal bool RuntimePresent {get{return File.Exists(RuntimeExe);}}
    static string Executable(bool vodka){return vodka?"vodka.exe":@"bin\larp.exe";}
    static string Index(string home,bool vodka){return Path.Combine(home,vodka?"runtime-0.9.0.txt":"larp-runtime-1.4-rc.2.txt");}
    string Bin {get{return Path.GetDirectoryName(RuntimeExe);}}
    string GameFolderFile {get{return Path.Combine(Home,"game-dir.txt");}}
    static string LocalPath(string path){
        if(String.IsNullOrWhiteSpace(path)||!Regex.IsMatch(path,@"^[a-zA-Z]:[\\/]")||path.Skip(2).Any(c=>c==':'||c=='"'||Char.IsControl(c)))
            throw new InvalidDataException("Choose a local folder.");
        string result=Path.GetFullPath(path);
        if(new DriveInfo(Path.GetPathRoot(result)).DriveType==DriveType.Network)
            throw new InvalidDataException("Select a local drive.");
        return result;
    }
    static string ReadLocation(string index){
        if(!File.Exists(index))return "";
        try{return LocalPath(File.ReadAllText(index).Trim());}
        catch(IOException){return "";}catch(ArgumentException){return "";}catch(InvalidDataException){return "";}
    }
    // Prefer the most recent installation. Each version keeps its own
    // selector, so older launchers can still open the original profile.
    internal static string PreviousVodka(string home){
        foreach(string path in new[]{
            ReadLocation(Path.Combine(home,"runtime-0.8.1.txt")),Path.Combine(home,"VODKA-0.8.1"),
            ReadLocation(Path.Combine(home,"runtime-0.7.7.txt")),Path.Combine(home,"VODKA-0.7.7"),
            ReadLocation(Path.Combine(home,"runtime-0.7.6.txt")),Path.Combine(home,"VODKA-0.7.6"),
            ReadLocation(Path.Combine(home,"runtime-0.7.5.txt")),Path.Combine(home,"VODKA-0.7.5"),
            ReadLocation(Path.Combine(home,"runtime-0.7.3.txt")),Path.Combine(home,"VODKA-0.7.3"),
            ReadLocation(Path.Combine(home,"runtime-0.7.1.txt")),Path.Combine(home,"VODKA-0.7.1"),
            ReadLocation(Path.Combine(home,"runtime.txt")),Path.Combine(home,"VODKA-0.7.0")}){
            if(path.Length>0 && File.Exists(Path.Combine(path,"vodka.exe")) &&
               Directory.Exists(Path.Combine(path,"data","7952987A")))return path;
        }
        return null;
    }
    internal static string LocateRuntime(string home,string choice,bool vodka){
        string exe=Executable(vodka);
        if(choice!=null){
            string selected=LocalPath(choice);
            if(!vodka && File.Exists(Path.Combine(selected,"larp.exe")) &&
                string.Equals(Path.GetFileName(selected.TrimEnd('\\','/')),"bin",StringComparison.OrdinalIgnoreCase))
                selected=Directory.GetParent(selected.TrimEnd('\\','/')).FullName;
            if(!vodka && !File.Exists(Path.Combine(selected,exe)) && File.Exists(Path.Combine(selected,"Larp",exe)))selected=Path.Combine(selected,"Larp");
            return selected;
        }
        string root=ReadLocation(Index(home,vodka));
        if(root.Length>0 && File.Exists(Path.Combine(root,exe)) && (vodka || RuntimeSetup.Digest(Path.Combine(root,exe))==LarpExeHash))return root;
        var adjacent=Path.GetDirectoryName(typeof(LegendsLauncher).Assembly.Location);
        string leaf=vodka?"VODKA-0.9.0":"LARP-1.4-rc.2";
        string local=Path.GetDirectoryName(Path.GetFullPath(home));
        string known=Path.Combine(local,vodka?@"Legends Tests\VODKA-0.9.0":@"Legends Launcher\LARP-1.4-rc.2");
        foreach(var p in new[]{Path.Combine(home,leaf),Path.Combine(adjacent,leaf),Path.Combine(adjacent,vodka?"Vodka":"Larp"),adjacent,known}){
            string file=Path.Combine(p,exe);
            if(!File.Exists(file))continue;
            if(!vodka && RuntimeSetup.Digest(file)!=LarpExeHash)continue;
            // A generic portable directory can still hold an earlier version.
            if(vodka && (p==adjacent || p==Path.Combine(adjacent,"Vodka")) &&
               RuntimeSetup.Digest(file)!=VodkaHash)continue;
            return LocalPath(p);
        }
        return Path.Combine(home,leaf);
    }
    internal void RememberRuntime(){
        using(LegendsLauncher.LockInstallation(Home)){
            if(GameBusy())throw new InvalidOperationException("Close the game before changing folders.");
            VerifyBase();
            EnsureFolders();
            WriteFile(Index(Home,Vodka),Encoding.UTF8.GetBytes(Root));
        }
    }
    void EnsureFolders(){
        Directory.CreateDirectory(Path.Combine(Root,"cache"));
        string path=PathFor("graphics");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        if(!File.Exists(path)){
            using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=new StreamWriter(f,new UTF8Encoding(false)))writer.WriteLine("[picture]");
        }
    }
    void RequireFile(string rel,string expected=null){
        string path=Path.Combine(Root,rel);
        if(!File.Exists(path))throw new FileNotFoundException(RuntimeName+" is missing "+rel+". Choose the extracted runtime folder.");
        if(expected==null)return;
        using(var src=File.OpenRead(path))using(var sha=SHA256.Create())
            if(BitConverter.ToString(sha.ComputeHash(src)).Replace("-","")!=expected)
                throw new InvalidDataException("The "+RuntimeName+" executable failed the SHA-256 check.");
    }
    // Fingerprint the unmodified v0.9.0 shader tree, including the promoted
    // binding sidecars. Each record is a lower-case relative path, '|', the
    // upper-case SHA-256 of its bytes and LF, sorted by ordinal path.
    static void VerifyVodkaShaders(string root){
        VerifyShaderSet(root,"0.9.0","6ADAFC9311405B7F180117C0C15CC7621BE1FE55A3F9ABC465C9266E1BAEA2A2");
    }
    static void VerifyShaderSet(string root,string version,string expected){
        string problem="The VODKA "+version+" shader pack is incomplete or changed. Restore the full shader-replace folder from the matching Windows ZIP.";
        string shaders=Path.Combine(root,"shader-replace");
        var files=new System.Collections.Generic.SortedDictionary<string,string>(StringComparer.Ordinal);
        foreach(string sub in new[]{"","nvidia-od"}){
            string dir=Path.Combine(shaders,sub);
            if(!Directory.Exists(dir) || (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException(problem);
            foreach(string file in Directory.EnumerateFileSystemEntries(dir)){
                var attrs=File.GetAttributes(file);
                if((attrs&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException(problem);
                string name=Path.GetFileName(file).ToLowerInvariant();
                if((attrs&FileAttributes.Directory)!=0){
                    if(sub.Length==0 && name=="nvidia-od")continue;
                    throw new InvalidDataException(problem);
                }
                if(name=="desktop.ini" || name=="thumbs.db")continue;
                string rel=sub.Length==0?name:sub+"/"+name;
                if(files.Count>=183 || files.ContainsKey(rel))throw new InvalidDataException(problem);
                files.Add(rel,file);
            }
        }
        if(files.Count!=183)throw new InvalidDataException(problem);
        using(var sha=SHA256.Create()){
            var manifest=new StringBuilder();
            foreach(var file in files){
                using(var src=File.OpenRead(file.Value)){
                    manifest.Append(file.Key).Append('|')
                            .Append(BitConverter.ToString(sha.ComputeHash(src)).Replace("-","")).Append('\n');
                }
            }
            if(BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(manifest.ToString()))).Replace("-","")!=expected)
                throw new InvalidDataException(problem);
        }
    }
    internal void VerifyBase(){
        SeparateStory();
        RequireFile(Executable(Vodka),Vodka?VodkaHash:
            LarpExeHash);
        if(File.Exists(Path.Combine(Root,Executable(!Vodka))))throw new InvalidDataException("Keep the two runtimes in separate folders for independent settings and saves.");
        RequireFile(Vodka?@"D3D12\D3D12Core.dll":@"bin\D3D12\D3D12Core.dll");
        if(Vodka){RequireFile("SDL3.dll");VerifyVodkaShaders(Root);}
        else VerifyLarpFiles(Root);
        if(!Directory.Exists(Path.Combine(Bin,"shader-replace")))throw new DirectoryNotFoundException("Missing shader-replace folder. Choose the complete runtime.");
    }
    internal void ValidateRuntime(){
        VerifyBase();
        if(Vodka && VisualCpp.Detect(Root)!=VisualCpp.Need.Ready)
            throw new InvalidOperationException(VisualCpp.Missing);
        var cfg=ReadValues();
        if(Setting.Same(cfg["upscaler"],"dlss"))RequireFile(Vodka?@"dlss\nvngx_dlss.dll":@"bin\dlss\nvngx_dlss.dll");
        if(Setting.Same(cfg["frame_generator"],"dlss") && !Setting.Same(cfg["frame_generation"],"off") && !Setting.Same(cfg["frame_generation"],"default")){
            if(Vodka)foreach(string lib in new[]{"sl.interposer","sl.common","sl.dlss_g","sl.reflex","sl.pcl","nvngx_dlssg"})RequireFile(@"streamline\"+lib+".dll");
            else RequireFile(@"bin\dlss\nvngx_dlssg.dll");
        }
        LaunchCommand();
    }
    internal ProcessStartInfo LaunchCommand(){
        var cfg=ReadValues();
        string mode=ByKey["console_mode"].Normalize(cfg["console_mode"]);
        string folder=LocalPath(GameFolder());
        string title=Path.Combine(folder,"game_scarlett_master.exe");
        if(!File.Exists(title))throw new FileNotFoundException("Choose your installed game folder.");
        string args="run \""+title+"\" --execute";
        if(Vodka || mode=="s")args+=" --console series-"+mode;
        if(!Vodka){
            var budget=new Setting{Key="stream_budget",Section="",Fallback="default"};
            string mb=ReadIni("options").Get(budget);
            if(!Setting.Same(mb,"default")){
                if(!Regex.IsMatch(mb,@"^[1-9][0-9]{0,6}$"))throw new InvalidDataException("Check stream_budget in options.ini.");
                args+=" --stream-budget "+mb;
            }
        }
        var p=new ProcessStartInfo(RuntimeExe,args+" -- -skipToIIS"){
            WorkingDirectory=Root,UseShellExecute=false,CreateNoWindow=true
        };
        var env=p.EnvironmentVariables;
        StripModeVariables(p);
        env["LARP_DATA_DIR"]=Path.Combine(Root,"data");
        env["LARP_CACHE_DIR"]=Path.Combine(Root,"cache");
        env["LARP_SHADER_REPLACE"]=Path.Combine(Bin,"shader-replace");
        env["LARP_DLSS_PATH"]=Path.Combine(Bin,"dlss");
        env["LARP_FSR_PATH"]=Path.Combine(Bin,"fsr");
        env["LARP_STREAMLINE_DIR"]=Path.Combine(Vodka?Root:Bin,"streamline");
        if(!Vodka)env["LARP_FRAME_RATE"]=ByKey["frame_rate"].Normalize(cfg["frame_rate"]);
        env["LARP_GAME_DIR"]=folder;
        env["LARP_NO_MODS"]="1";
        if(Vodka)env["LARP_RAIN_FIX"]="1";
        env["LARP_DS_TRIGGERS"]="1";
        env["LARP_PROMPTS"]="auto";
        env["LARP_PIPELINE_BANNER"]="startup";
        env["LARP_MNK_BINDINGS"]=Path.Combine(Root,@"data\bindings.ini");
        env["LARP_DS_HAPTICS"]="1";
        env["LARP_DS_TRIGGER_STRENGTH"]="strong";
        env["LARP_DS_LIGHTBAR"]="dynamic";
        env["LARP_SESSION_WATCH"]="0";
        // VODKA reads its frame cap from settings.ini. LARP uses options.ini instead.
        return p;
    }
}
