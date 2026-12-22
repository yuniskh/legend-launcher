using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

internal sealed class Setting
{
    internal string Key, Label, Help, Group, Section, File, Fallback;
    internal List<string> Choices = new List<string>();
    internal bool Experimental;
    internal static bool Same(string a, string b) { return String.Equals(a,b,StringComparison.OrdinalIgnoreCase); }
    internal string Normalize(string value)
    {
        value = (value ?? "").Trim();
        if (value.Length > 2048 || value.Any(Char.IsControl)) throw new InvalidDataException(Label + " contains invalid text.");
        string known=Choices.FirstOrDefault(x=>Same(x,value));
        if (known==null) throw new InvalidDataException("Choose a supported value for " + Label + ".");
        return known;
    }
    internal string Display(string value)
    {
        if (value == null) return "";
        if (Same(value,"default")) return "Default";
        if (Key=="resolution") return value.Replace("x"," × ");
        if (Key=="frame_rate") return value+" FPS";
        if (Key=="frame_generation") return value.Replace("x","×").Replace("off","Off");
        if (Key=="upscaler_mode" && value=="native") return "Native AA";
        if (Key=="console_mode") return value=="s" ? "Series S" : "Series X";
        switch(value) {
            case "dlss": return "DLSS"; case "fsr": return "FSR"; case "mvfg": return "MVFG";
            case "ditto": case "dittosr": return "DittoSR"; case "on": return "On"; case "off": return "Off";
        }
        if (Key=="language" || value.Length==0) return value;
        return Char.ToUpperInvariant(value[0])+value.Substring(1);
    }
}

internal sealed class IniText
{
    readonly List<string> lines;
    readonly string newline;
    readonly Encoding encoding;
    readonly bool bom;
    static readonly Regex KeyLine=new Regex(@"^(\s*([A-Za-z_0-9]+)\s*=\s*)(.*)$");
    internal IniText(string path,string fallback)
    {
        string text=fallback;
        encoding=new UTF8Encoding(false);
        if (File.Exists(path)) {
            byte[] bytes=File.ReadAllBytes(path);
            int lead=0;
            if(bytes.Length>=3 && bytes[0]==0xef && bytes[1]==0xbb && bytes[2]==0xbf) {encoding=new UTF8Encoding(true);lead=3;}
            else if(bytes.Length>=2 && bytes[0]==0xff && bytes[1]==0xfe) {encoding=Encoding.Unicode;lead=2;}
            else if(bytes.Length>=2 && bytes[0]==0xfe && bytes[1]==0xff) {encoding=Encoding.BigEndianUnicode;lead=2;}
            bom=lead!=0;
            text=encoding.GetString(bytes,lead,bytes.Length-lead);
        }
        newline=text.Contains("\r\n") ? "\r\n" : text.Contains("\n") ? "\n" : Environment.NewLine;
        lines=new List<string>(Regex.Split(text,@"\r\n|\r|\n"));
    }
    static string SectionOf(string line) {
        string t=line.Trim();
        return t.StartsWith("[") && t.EndsWith("]") ? t.Substring(1,t.Length-2).Trim() : null;
    }
    int Locate(Setting s) {
        string section=""; int found=-1;
        for(int n=0;n<lines.Count;n++) {
            string heading=SectionOf(lines[n]); if(heading!=null) {section=heading;continue;}
            if(!Setting.Same(section,s.Section)) continue;
            var m=KeyLine.Match(lines[n]);
            if(m.Success && Setting.Same(m.Groups[2].Value,s.Key)) found=n;
        }
        return found;
    }
    internal string Get(Setting s) {
        int n=Locate(s); if(n<0) return s.Fallback;
        string raw=KeyLine.Match(lines[n]).Groups[3].Value;
        int cut=raw.IndexOfAny(new[]{';','#'}); return (cut>=0?raw.Substring(0,cut):raw).Trim();
    }
    internal bool Has(Setting s){return Locate(s)>=0;}
    internal void Set(Setting s,string value) {
        int n=Locate(s);
        if(n>=0) {
            var m=KeyLine.Match(lines[n]); string old=m.Groups[3].Value;
            int comment=old.IndexOfAny(new[]{';','#'});
            string prev=comment<0?old:old.Substring(0,comment);
            string tail=prev.Substring(prev.TrimEnd().Length)+(comment<0?"":old.Substring(comment));
            lines[n]=m.Groups[1].Value+value+tail; return;
        }
        int insert=0; bool inSection=s.Section.Length==0, seen=inSection;
        for(int i=0;i<lines.Count;i++){
            string h=SectionOf(lines[i]);
            if(h!=null){inSection=Setting.Same(h,s.Section); if(inSection)seen=true;}
            if(inSection)insert=i+1;
        }
        if(!seen){if(lines.Count>0 && lines.Last()!="")lines.Add("");lines.Add("["+s.Section+"]");insert=lines.Count;}
        if(insert==lines.Count && insert>0 && lines[insert-1]=="")insert--;
        lines.Insert(insert,s.Key+" = "+value);
        if(lines.Last()!="")lines.Add("");
    }
    internal byte[] Bytes() {
        byte[] body=encoding.GetBytes(String.Join(newline,lines));
        return bom ? encoding.GetPreamble().Concat(body).ToArray() : body;
    }
}

internal sealed partial class LauncherConfig
{
    internal readonly string Home, Root;
    internal readonly Dictionary<string,Setting> ByKey=new Dictionary<string,Setting>(StringComparer.OrdinalIgnoreCase);
    internal readonly List<Setting> Specs=new List<Setting>();
    readonly string template;
    internal LauncherConfig(string home,string choice=null,bool vodka=true) {
        Home=home; Vodka=vodka;
        Root=LocateRuntime(home,choice,vodka);
        using(var reader=new StreamReader(LegendsLauncher.Resource(vodka?"choices.tsv":"larp-choices.tsv"))) template=reader.ReadToEnd();
        ParseSchema();
    }
    void Add(Setting s){Specs.Add(s);ByKey.Add(s.Key,s);}
    void ParseSchema() {
        foreach(string raw in Regex.Split(template,@"\r\n|\n")){
            if(raw.Length==0)continue;
            string[] fields=raw.Split('\t');
            if(fields.Length!=4)throw new InvalidDataException("Invalid settings table.");
            string section=fields[0],key=fields[1],label=fields[2],choices=fields[3];
            var s=new Setting{Key=key,Label=label,Help=label,Group="Display",Section=section,File="graphics",Fallback="default",Experimental=section=="untested" || key=="frame_warp"};
            foreach(string option in choices.Split(',')){
                string v=option.Trim(); if(v=="default (off)")v="default";
                var range=Regex.Match(v,@"^(\d+) to (\d+)$");
                if(range.Success){int first=Int32.Parse(range.Groups[1].Value),last=Int32.Parse(range.Groups[2].Value);for(int i=first;i<=last;i++)s.Choices.Add(i.ToString(CultureInfo.InvariantCulture));}
                else if(v.Length>0)s.Choices.Add(v);
            }
            if(!s.Choices.Contains("default"))throw new InvalidDataException("Bad choices for "+key);
            if(section=="untested" || section=="layer")s.Group="Advanced";
            else if(key.StartsWith("fov_") || key.StartsWith("hud_") || key=="first_person" || key=="language")s.Group="Camera & HUD";
            else if(new[]{"frame_rate","frame_generation","frame_generator","reflex","nvapi_cvv","sync_interval","texture_detail"}.Contains(key))s.Group="Performance";
            if(key=="frame_rate"){
                if(!Vodka){s.File="options";s.Section="";s.Fallback="60";s.Choices.Remove("default");}
                s.Label="Frame-rate cap";s.Help="Real frames per second the game targets. Generated frames are additional.";
            }
            if(key=="first_person_fov"||key=="panel_scale")s.Group="Camera & HUD";
            if(Vodka && key=="panel_scale"){s.Label="F9 overlay size";s.Help="Resize the performance overlay. Use F10 to adjust the settings menu separately.";}
            if(Vodka && key=="frame_rate")s.Help="Limit the game's own frame rate. 120 FPS is optional. Generated frames are additional.";
            if(Vodka && key=="hdr_peak_brightness")s.Help="Match the peak brightness of your HDR display. VODKA defaults to 1000 nits.";
            if(Vodka && key=="hdr_black_level")s.Help="Lower values deepen shadows. VODKA defaults to 50.";
            if(Vodka && key=="hdr_brightness")s.Help="Adjust the overall HDR picture. VODKA defaults to 50.";
            if(Vodka && key=="hdr_paper_white")s.Help="Adjust the HUD, menus and overlays in HDR. VODKA defaults to 150 nits.";
            if(Vodka && key=="perf_alerts")s.Help="Auto warns about performance drops. Always shows the current limiter. Press F11 to dismiss.";
            if(Vodka && key=="perf_alerts")s.Group="Performance";
            if(Vodka && key=="left_stick_sensitivity"){s.Group="Camera & HUD";s.Help="100% is standard. Lower values reduce the maximum speed of movement and steering.";}
            if(Vodka && key=="left_stick_curve"){s.Group="Camera & HUD";s.Help="Linear is standard. Quadratic gives finer control near the center.";}
            if(Vodka && key=="right_stick_sensitivity"){s.Group="Camera & HUD";s.Help="100% is standard. Lower values reduce the maximum speed of camera turning.";}
            if(Vodka && key=="right_stick_curve"){s.Group="Camera & HUD";s.Help="Linear is standard. Quadratic gives finer control near the center.";}
            if(Vodka && key=="frame_warp")s.Help="Experimental. Requires an RTX GPU, an active upscaler and the NVIDIA Frame Warp library.";
            if(Vodka && key=="frame_warp_reach"){s.Experimental=true;s.Help="Maximum rotation per frame. Above 1.9 degrees, screen edges may smear.";}
            if(Vodka && key=="rain_fix")s.Help="Override rain outside missions and cutscenes. Default follows VODKA.";
            if(Vodka && key=="frame_pacing"){s.Group="Performance";s.Label="Smooth frame pacing";s.Help="Even out frame times below the cap. This can add a little input delay.";}
            if(Vodka && key=="texture_sharpness"){s.Group="Performance";s.Label="Texture sharpness";s.Help="Try Soft if fine details shimmer while upscaling.";}
            if(Vodka && key=="anisotropic_filtering"){s.Group="Performance";s.Label="16x anisotropic filtering";s.Help="Keep surfaces sharper at an angle. Changes may rebuild some pipelines.";}
            if(Vodka && key=="full_reflections"){s.Group="Performance";s.Label="Full-detail reflections";s.Help="Higher detail in water and glass can lower FPS. Restart to apply.";}
            if(key=="frame_warp_reach"||key=="frame_warp"||key=="crowd_density"||key=="traffic_density"||key=="draw_scale")s.Group="Performance";
            if(key=="resolution"){s.Label="Output resolution";s.Help="Sets the size of the game window and the final image.";}
            if(key=="upscaler_mode"){s.Label="Upscaling quality";s.Help="Quality reconstructs from a lower resolution. Native AA uses the full output resolution, including DLAA with DLSS.";}
            if(key=="frame_generation"){s.Help="Adds generated frames between rendered frames. Off keeps only the game's rendered frames.";}
            if(key=="reflex"){s.Help="NVIDIA latency control. Boost also keeps GPU clocks high.";}
            if(key=="exposure"){s.Help="Adjusts finished image brightness in exposure stops.";}
            if(key=="texture_detail"){s.Help="Full uses the game's texture detail. Lower levels reduce demand on video memory.";}
            Add(s);
        }
        var console=new Setting{Key="console_mode",Label="Console profile",Help="Series X uses the higher resource budget. Series S is the lighter profile.",Group="Performance",Section="launcher",File="launcher",Fallback="x"};
        console.Choices.AddRange(new[]{"x","s"});Add(console);
    }
    internal string PathFor(string file) {
        if(file=="graphics")return Path.Combine(Root,@"data\7952987A\settings.ini");
        if(file=="launcher")return Path.Combine(Vodka?Home:Root,Vodka?"launcher.ini":"legend-rc2.ini");
        if(file=="options" && !Vodka)return Path.Combine(Root,"options.ini");
        throw new ArgumentException("Unknown settings file");
    }
    IniText ReadIni(string file){return new IniText(PathFor(file),file=="launcher"?"[launcher]\r\n":"");}
    Dictionary<string,string> ReadValues(){
        var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var grp in Specs.GroupBy(s=>s.File)){var ini=ReadIni(grp.Key);foreach(var s in grp)values[s.Key]=ini.Get(s);}
        return values;
    }
    void WriteFile(string path,byte[] bytes){using(var ms=new MemoryStream(bytes))LegendsLauncher.WriteAtomic(path,ms);}
    string Pending {get{
        using(var sha=SHA256.Create())return Path.Combine(Home,(Vodka?".pending-":".pending-larp-")+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Root.ToUpperInvariant()))).Replace("-",""));
    }}
    void Recover(){
        if(!File.Exists(Pending))return;
        var edits=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(string line in File.ReadAllLines(Pending)){
            var fields=line.Split('\t'); Setting s;
            if(fields.Length!=2 || !ByKey.TryGetValue(fields[0],out s))throw new InvalidDataException("Could not read the pending settings change.");
            edits[s.Key]=s.Normalize(Encoding.UTF8.GetString(Convert.FromBase64String(fields[1])));
        }
        foreach(var group in edits.GroupBy(e=>ByKey[e.Key].File)){
            var ini=ReadIni(group.Key);bool changed=false;
            foreach(var e in group){Setting s=ByKey[e.Key];if(!Setting.Same(ini.Get(s),e.Value)){ini.Set(s,e.Value);changed=true;}}
            if(changed)WriteFile(PathFor(group.Key),ini.Bytes());
        }
        File.Delete(Pending);
    }
    internal Dictionary<string,string> Load(){
        using(LegendsLauncher.LockInstallation(Home)){if(RuntimePresent && File.Exists(Pending) && !GameBusy()){VerifyBase();Recover();}return ReadValues();}
    }
    internal Dictionary<string,string> Save(IDictionary<string,string> requested,IDictionary<string,string> baseline){
        using(LegendsLauncher.LockInstallation(Home)){
            if(GameBusy())throw new InvalidOperationException("Close the game before applying graphics settings.");
            VerifyBase();
            EnsureFolders();
            Recover();
            var current=ReadValues();var edits=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var p in requested){
                var s=ByKey[p.Key]; string v=s.Normalize(p.Value);
                if(Setting.Same(current[p.Key],v))continue;
                if(!Setting.Same(current[p.Key],baseline[p.Key]))throw new InvalidOperationException(s.Label+" changed outside this window. Choose Reload, then apply your choice again.");
                edits[p.Key]=v;current[p.Key]=v;
            }
            if(edits.Count==0)return current;
            if(edits.Keys.Any(k=>k=="upscaler"||k=="frame_generator"||k=="frame_generation")){
                string fg=current["frame_generation"],backend=current["frame_generator"];
                if(Regex.IsMatch(fg,@"^[2-6]x$")){
                    if(current["upscaler"]=="off")throw new InvalidDataException("Frame generation requires an upscaler. Choose an upscaler or turn frame generation off.");
                    if((backend=="fsr" || backend=="ditto")&&fg!="2x")throw new InvalidDataException("This frame generator supports 2×. Choose 2× or select another frame generator.");
                }
            }
            string journal=String.Join("\n",edits.Select(e=>e.Key+"\t"+Convert.ToBase64String(Encoding.UTF8.GetBytes(e.Value))));
            WriteFile(Pending,Encoding.UTF8.GetBytes(journal));Recover();return current;
        }
    }
    internal string GameFolder(){
        return ReadLocation(GameFolderFile);
    }
    internal bool GamePresent(){string folder=GameFolder().Trim();return folder.Length>0 && File.Exists(Path.Combine(folder,"game_scarlett_master.exe"));}
    internal void SetGameFolder(string folder){
        string full=LocalPath(folder);
        if(!File.Exists(Path.Combine(full,"game_scarlett_master.exe")))throw new InvalidDataException("Choose the folder containing game_scarlett_master.exe.");
        using(LegendsLauncher.LockInstallation(Home)){
            if(GameBusy())throw new InvalidOperationException("Close the game before changing its folder.");
            WriteFile(GameFolderFile,Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(full)).ToArray());
        }
    }
    internal bool GameBusy(){
        var running=Process.GetProcessesByName("vodka").Concat(Process.GetProcessesByName("larp")).ToArray();
        foreach(var process in running)process.Dispose();
        return running.Length!=0;
    }
    internal void ValidateGame(){
        if(!GamePresent())throw new InvalidOperationException("Choose the game folder on the Home screen.");
        ValidateRuntime();
    }
    internal void StartGame(){StartSession(false);}
    internal void StartSession(bool multiplayer){
        using(LegendsLauncher.LockInstallation(Home)){
            if(GameBusy())throw new InvalidOperationException("The game is already running.");
            VerifyBase();Recover();ValidateGame();EnsureFolders();
            var plan=multiplayer?MultiplayerPlan():LaunchCommand();
            if(!LegendsLauncher.CanLaunch){CheckedPlan=plan;return;}
            using(var p=Process.Start(plan)){
                if(p==null)throw new InvalidOperationException("Windows could not start "+RuntimeName+".");
            }
        }
    }
}
