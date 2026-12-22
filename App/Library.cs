using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Legend {
    // Profiles live in the Windows account. Only the user can add a program.
    public sealed class Library {
        public int Format = 1;
        public string Favorite = "";
        public List<Entry> Items = new List<Entry>();
        public Entry Initial() { return Items.Find(x => x.Id == Favorite) ?? Items.FirstOrDefault(); }
    }

    public sealed class Entry {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name = "", Subtitle = "Local application", Program = "", Working = "", Arguments = "";
        public bool Minimize = true, Quiet, Fixed;
        public string Confirmation = "";
        public string[] Busy = new string[0], ClearPrefixes = new string[0], Absent = new string[0];
        public Dictionary<string,string> Variables = new Dictionary<string,string>();
        public Dictionary<string,string> Checks = new Dictionary<string,string>();
        public List<Option> Options = new List<Option>();

        public void Validate() {
            Guid guid;
            if (!Guid.TryParseExact(Id, "N", out guid) || String.IsNullOrWhiteSpace(Name) || Name.Length > 64 ||
                Name.Any(Char.IsControl) || Arguments == null || Arguments.Length > 8192 || Arguments.Any(Char.IsControl))
                throw new InvalidDataException("Check the profile name and launch arguments.");
            Storage.Local(Program);
            if (!Program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Select a Windows .exe file.");
            if (!String.IsNullOrEmpty(Working)) Storage.Local(Working);
            if (Checks == null || Variables == null || Absent == null || Busy == null || ClearPrefixes == null || Options == null)
                throw new InvalidDataException("Profile fields are missing.");
            if (!Fixed && (Checks.Count + Variables.Count + Absent.Length + ClearPrefixes.Length + Busy.Length != 0 || Quiet ||
                Options.Any(o=>!String.IsNullOrEmpty(o.Variable) || !o.IsSwitch())))
                throw new InvalidDataException("Use a separate managed profile for advanced settings.");
        }

        [ScriptIgnore] public string Folder { get { return String.IsNullOrWhiteSpace(Working) ? Path.GetDirectoryName(Program) : Working; } }
        public void CheckPaths() {
            Validate();
            if (!File.Exists(Program)) throw new FileNotFoundException("Program missing. Check your installation or select its new location.");
            if (!Directory.Exists(Folder)) throw new DirectoryNotFoundException("Working folder missing. Check the folder in your profile.");
            if (String.Equals(Path.GetFullPath(Program), typeof(Entry).Assembly.Location, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Choose the application you want to open instead of this launcher.");
            foreach (string file in Absent) {
                Storage.Local(file);
                if (File.Exists(file) || Directory.Exists(file)) throw new IOException("Resolve pending changes before launching. Check " + Path.GetFileName(file));
            }
        }

        public void CheckIdle() {
            foreach (string name in Busy) {
                using (var p = Process.GetProcessesByName(name).FirstOrDefault())
                    if (p != null) throw new IOException("Close the active session first.");
            }
        }

        public ProcessStartInfo Plan() {
            CheckPaths();
            foreach (var item in Checks) {
                Storage.Local(item.Key);
                if (!File.Exists(item.Key)) throw new IOException("Missing required file • " + Path.GetFileName(item.Key));
                if (item.Value != "" && !String.Equals(Storage.Hash(item.Key), item.Value, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("File changed • " + Path.GetFileName(item.Key) + ". Verify the installation before playing.");
            }
            var step = new ProcessStartInfo(Program, Arguments) { UseShellExecute = false, WorkingDirectory = Folder, CreateNoWindow = Quiet };
            foreach (string prefix in ClearPrefixes) {
                if (String.IsNullOrEmpty(prefix)) throw new InvalidDataException("Missing environment prefix.");
                foreach (string key in step.EnvironmentVariables.Keys.Cast<string>().ToArray())
                    if (key.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) step.EnvironmentVariables.Remove(key);
            }
            foreach (var pair in Variables) step.EnvironmentVariables[pair.Key] = pair.Value;
            foreach (var opt in Options) {
                string value = opt.Read();
                if (!opt.Values.Contains(value)) throw new InvalidDataException("Unsupported value for " + opt.Label + ". Check the settings file.");
                if (!String.IsNullOrEmpty(opt.Variable)) {
                    step.EnvironmentVariables[opt.Variable] = value;
                }
            }
            return step;
        }
    }

    // A local managed profile may expose a fixed set of existing INI values.
    // No files are written on startup, selection, file check, or launch.
    public sealed class Option {
        public string Label = "", FileName = "", Section = "", Key = "", Variable = "";
        public string[] Values = new string[0];
        public string[] Labels = new string[0];

        static readonly string[][] Switches = {
            new[]{"off","on"}, new[]{"false","true"}, new[]{"no","yes"}
        };
        public bool IsSwitch() {
            return Values!=null && Switches.Any(pair=>pair.SequenceEqual(Values,StringComparer.OrdinalIgnoreCase));
        }

        // Restrict linked options to recognisable booleans, never arbitrary strings or secrets.
        public static List<Option> Discover(string file) {
            string source=Storage.ReadIni(file), section="";
            var options=new List<Option>();
            foreach (var line in source.Split('\n')) {
                string part=line.TrimStart('\uFEFF').Split(';','#')[0].Trim();
                if(part.StartsWith("[") && part.EndsWith("]")) {
                    section=part.Substring(1,part.Length-2).Trim();
                    continue;
                }
                int eq=part.IndexOf('=');
                if(eq<1)continue;
                string key=part.Substring(0,eq).Trim();
                string value=part.Substring(eq+1).Trim();
                if(!Regex.IsMatch(key,@"^[a-zA-Z0-9_. -]{1,64}$"))continue;
                var pair=Switches.FirstOrDefault(p=>p.Contains(value,StringComparer.OrdinalIgnoreCase));
                if(pair==null)continue;
                bool upper=value==value.ToUpperInvariant();
                var values=pair.Select(s=>upper?s.ToUpperInvariant():Char.IsUpper(value[0])?Char.ToUpperInvariant(s[0])+s.Substring(1):s).ToArray();
                if(!values.Contains(value))continue;
                var item=new Option {FileName=file, Section=section, Key=key, Values=values, Labels=new[]{"Off","On"},
                    Label=(section.Length==0?"":section+" / ")+key.Replace('_',' ')};
                if(item.ReadFrom(source)!=value) throw new InvalidDataException("Check the section and key names in the selected file.");
                options.Add(item);
                if(options.Count>48)throw new InvalidDataException("Choose a smaller settings file with up to 48 switches.");
            }
            if(options.Count==0)throw new InvalidDataException("No on/off, true/false or yes/no switches were found. Choose a UTF-8 INI file.");
            return options;
        }
        public string Read() { return ReadFrom(Storage.ReadIni(FileName)); }
        public string ReadFrom(string text) {
            int start,end;
            Locate(text,out start,out end);
            return text.Substring(start,end-start);
        }
        public string Replace(string text,string oldValue,string newValue) {
            int start,end;
            Locate(text,out start,out end);
            if (text.Substring(start,end-start) != oldValue)
                throw new IOException("This setting changed elsewhere. Reopen the profile and try again.");
            if (!Values.Contains(newValue) || !Regex.IsMatch(newValue, @"^[a-zA-Z0-9_./+-]+$"))
                throw new InvalidDataException("Unsupported choice for " + Label);
            return text.Substring(0,start) + newValue + text.Substring(end);
        }
        void Locate(string text, out int start, out int end) {
            bool inside = Section == "";
            start = end = -1;
            foreach (Match m in Regex.Matches(text, @"(?m)^[^\r\n]+")) {
                string line = m.Value;
                string clean = line.Split(';','#')[0].TrimStart('\uFEFF').Trim();
                if (clean.StartsWith("[") && clean.EndsWith("]")) {
                    inside = String.Equals(clean.Substring(1,clean.Length-2).Trim(),Section,StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                int eq = line.IndexOf('=');
                if (!inside || eq<1 || !String.Equals(line.Substring(0,eq).TrimStart('\uFEFF').Trim(),Key,StringComparison.OrdinalIgnoreCase)) continue;
                if (start != -1) throw new InvalidDataException("Duplicate setting • " + Label);
                string raw = line.Substring(eq+1).Split(';','#')[0];
                string value = raw.Trim();
                if (value.Length == 0) throw new InvalidDataException("Empty setting • " + Label);
                start = m.Index + eq + 1 + raw.Length - raw.TrimStart().Length;
                end = start + value.Length;
            }
            if (start < 0) throw new InvalidDataException("Could not find the setting for " + Label + ".");
        }
    }

    public static class Storage {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false,true);
        static JavaScriptSerializer Codec() { return new JavaScriptSerializer { MaxJsonLength=4194304, RecursionLimit=16 }; }
        public static string PathToLibrary {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Legend","library.json"); }
        }
        public static void Local(string file) {
            if (String.IsNullOrWhiteSpace(file) || !Regex.IsMatch(file,@"^[a-zA-Z]:\\") ||
                file.IndexOf(':',2)>=0 || file.Any(Char.IsControl) || Path.GetFullPath(file)!=file ||
                new DriveInfo(file.Substring(0,1)).DriveType==DriveType.Network)
                throw new InvalidDataException("Use a full path on a local drive.");
        }
        public static string Hash(string file) {
            using (var alg = SHA256.Create())
            using (var input = File.OpenRead(file)) return BitConverter.ToString(alg.ComputeHash(input)).Replace("-","");
        }
        public static Library Load(string file) {
            Local(file);
            if (!File.Exists(file)) return new Library();
            if (new FileInfo(file).Length>4194304) throw new InvalidDataException("The library file is too large.");
            Library lib = Codec().Deserialize<Library>(File.ReadAllText(file,Utf8));
            Validate(lib);
            return lib;
        }
        static void Validate(Library lib) {
            if (lib==null || lib.Format!=1 || lib.Items==null || lib.Items.Count>256 ||
                lib.Items.Any(x=> x==null) || lib.Items.Select(x=>x.Id).Distinct().Count()!=lib.Items.Count)
                throw new InvalidDataException("This library is unreadable. The original was left intact.");
            foreach (Entry x in lib.Items) x.Validate();
        }
        public static void Save(string file,Library lib) {
            Validate(lib);
            Local(file);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string json = Codec().Serialize(lib);
            if (Utf8.GetByteCount(json)>4194304) throw new IOException("The library has reached its size limit.");
            Atomic(file,json,file+".bak");
        }
        public static Entry Copy(Entry value) {
            return Codec().Deserialize<Entry>(Codec().Serialize(value));
        }
        static void Atomic(string file,string text,string backup) {
            string tmp = file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                File.WriteAllText(tmp,text,Utf8);
                if (File.Exists(file)) {
                    if ((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0) throw new IOException("Cannot save through a linked file.");
                    File.Replace(tmp,file,backup);
                } else File.Move(tmp,file);
            } finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
        public static string ReadIni(string file) {
            Local(file);
            if (!file.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) || !File.Exists(file) ||
                new FileInfo(file).Length>1048576 || (File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Cannot read the local INI settings.");
            return Utf8.GetString(File.ReadAllBytes(file));
        }
        public static void Apply(Entry profile, string[] before, string[] selected) {
            profile.CheckIdle();
            profile.Validate();
            if (profile.Options.Count != before.Length || before.Length != selected.Length)
                throw new InvalidDataException("Reopen the profile before saving.");
            var originals=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            var edits=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            for (int i=0; i<before.Length; ++i) {
                if(before[i] == selected[i]) continue;
                var opt = profile.Options[i];
                if (!edits.ContainsKey(opt.FileName)) originals[opt.FileName]=edits[opt.FileName]=ReadIni(opt.FileName);
                edits[opt.FileName]=opt.Replace(edits[opt.FileName],before[i],selected[i]);
            }
            var written=new List<string>();
            var token=".legend-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".bak";
            try {
                foreach (var item in edits) {
                    if(ReadIni(item.Key)!=originals[item.Key]) throw new IOException("Settings changed. Reopen the profile.");
                    Atomic(item.Key,item.Value,item.Key+token);
                    written.Add(item.Key);
                }
            } catch {
                foreach(string path in written) if(ReadIni(path)==edits[path]) Atomic(path,originals[path],null);
                throw;
            }
        }
    }
}
