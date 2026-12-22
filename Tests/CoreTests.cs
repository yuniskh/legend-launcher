using System;
using System.IO;
using System.Linq;
using System.Text;
using Legend;

internal static class CoreTests
{
    static int passed;
    static string folder, program;

    static void Expect(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
        ++passed;
    }

    static void Reject<T>(Action action, string description) where T : Exception
    {
        try { action(); }
        catch (T) { ++passed; return; }
        throw new Exception("Expected rejection of " + description);
    }

    static Entry Sample()
    {
        return new Entry { Name = "Sample \u03b1", Program = program, Arguments = "--title \"two words\"" };
    }

    static void Paths()
    {
        Entry entry = Sample();
        var plan = entry.Plan();
        Expect(plan.FileName == program && plan.Arguments == entry.Arguments, "Program and argument boundaries");
        Expect(!plan.UseShellExecute && plan.WorkingDirectory == folder, "Direct plan and default folder");
        entry.Working = Path.Combine(folder, "Work files");
        Reject<DirectoryNotFoundException>(() => entry.Plan(), "missing working folder");
        Directory.CreateDirectory(entry.Working);
        Expect(entry.Plan().WorkingDirectory == entry.Working, "Explicit working folder");

        entry.Program = Path.Combine(folder, "missing.exe");
        Reject<FileNotFoundException>(() => entry.Plan(), "missing program");
        entry.Program = Path.Combine(folder, "script.cmd");
        Reject<InvalidDataException>(() => entry.Validate(), "non-executable extension");
        Reject<InvalidDataException>(() => Storage.Local("relative.exe"), "relative path");
        Reject<InvalidDataException>(() => Storage.Local(program + ":stream"), "alternate stream");
        Reject<InvalidDataException>(() => Storage.Local(Path.Combine(folder, "sub", "..", "sample.exe")), "unnormalized path");

        entry = Sample();
        entry.Name = "line\nbreak";
        Reject<InvalidDataException>(() => entry.Validate(), "control in name");
        entry.Name = "Example";
        entry.Arguments = "--flag\r\n--second";
        Reject<InvalidDataException>(() => entry.Validate(), "control in arguments");
        entry.Arguments = "";
        entry.Variables.Add("TEST_SETTING", "demo");
        Reject<InvalidDataException>(() => entry.Validate(), "unmanaged overrides");
    }

    static void RoundTrip()
    {
        string path = Path.Combine(folder, "Data", "library.json");
        Library lib = Storage.Load(path);
        Expect(lib.Initial() == null && !File.Exists(path), "Missing library opens empty without creating it");
        Entry first = Sample(), second = Sample();
        second.Name = "Alternate";
        second.Fixed = true;
        second.Minimize = false;
        second.Checks[program] = "";
        second.Options.Add(Setting(Path.Combine(folder, "sample.ini"), "Mode", "a", "b"));
        lib.Items.Add(first);
        lib.Items.Add(second);
        lib.Favorite = second.Id;
        Storage.Save(path, lib);

        Library restored = Storage.Load(path);
        Entry favorite = restored.Initial();
        Expect(restored.Items.Count == 2 && favorite.Id == second.Id, "Favorite survives reload");
        Expect(restored.Items[0].Name == first.Name && restored.Items[0].Arguments == first.Arguments,
               "Unicode name and quoted arguments survive reload");
        Expect(favorite.Fixed && !favorite.Minimize && favorite.Checks.ContainsKey(program) &&
               favorite.Options.Single().Values.SequenceEqual(new[] { "a", "b" }), "Managed fields survive reload");
        Entry copy = Storage.Copy(favorite);
        copy.Options[0].Values[0] = "edited";
        copy.Checks.Clear();
        Expect(favorite.Options[0].Values[0] == "a" && favorite.Checks.Count == 1, "Copy isolates nested edits");

        restored.Items.Remove(favorite);
        Expect(restored.Initial().Id == first.Id, "Missing favorite falls back to first entry");
        byte[] old = File.ReadAllBytes(path);
        Storage.Save(path, restored);
        Expect(File.ReadAllBytes(path + ".bak").SequenceEqual(old), "Previous library backed up byte for byte");
        Expect(Storage.Load(path).Items.Count == 1, "Replacement persisted");
        byte[] current = File.ReadAllBytes(path);
        restored.Items.Add(Storage.Copy(restored.Items[0]));
        Reject<InvalidDataException>(() => Storage.Save(path, restored), "duplicate identifier");
        Expect(File.ReadAllBytes(path).SequenceEqual(current), "Rejected save leaves library intact");

        string invalid = Path.Combine(folder, "unsupported.json");
        File.WriteAllText(invalid, "{\"Format\":99,\"Items\":[]}");
        Reject<InvalidDataException>(() => Storage.Load(invalid), "unknown library version");
    }

    static void Requirements()
    {
        var entry = Sample();
        entry.Fixed = true;
        string file = Path.Combine(folder, "required.bin");
        entry.Checks[file] = "";
        Reject<IOException>(() => entry.Plan(), "missing required file");
        File.WriteAllBytes(file, new byte[] { 97, 98, 99 });
        Expect(entry.Plan().FileName == program, "Presence-only requirement");
        entry.Checks[file] = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        Expect(entry.Plan().FileName == program, "SHA-256 matches known bytes regardless of case");
        File.AppendAllText(file, "d");
        Reject<IOException>(() => entry.Plan(), "changed required file");
        entry.Checks.Clear();
        entry.Absent = new[] { file };
        Reject<IOException>(() => entry.Plan(), "pending file");
        entry.Absent = new[] { folder };
        Reject<IOException>(() => entry.Plan(), "pending directory");
    }

    static Option Setting(string path, string key, params string[] values)
    {
        return new Option { FileName = path, Label = key, Section = "General", Key = key, Values = values };
    }

    static void EnvironmentScope()
    {
        string prefix = "CORE_" + Guid.NewGuid().ToString("N").ToUpperInvariant() + "_";
        string remove = prefix + "REMOVE", replace = prefix + "REPLACE", mode = prefix + "MODE";
        string keep = "OTHER_" + prefix;
        string ini = Path.Combine(folder, "environment.ini");
        string original = "[General]\nMode=fast\n";
        File.WriteAllText(ini, original);
        var entry = Sample();
        entry.Fixed = true;
        entry.Quiet = true;
        entry.ClearPrefixes = new[] { prefix.ToLowerInvariant() };
        entry.Variables[replace] = "child";
        Option option = Setting(ini, "Mode", "fast", "slow");
        option.Variable = mode;
        entry.Options.Add(option);
        try
        {
            Environment.SetEnvironmentVariable(remove, "parent");
            Environment.SetEnvironmentVariable(replace, "parent");
            Environment.SetEnvironmentVariable(keep, "untouched");
            var plan = entry.Plan();
            Expect(plan.CreateNoWindow && !plan.UseShellExecute, "Quiet direct plan");
            var variables = plan.EnvironmentVariables;
            Expect(variables[remove] == null && variables[keep] == "untouched", "Prefix removal scoped to matching keys");
            Expect(variables[replace] == "child" && variables[mode] == "fast", "Overrides follow removal and reflect INI");
            Expect(Environment.GetEnvironmentVariable(remove) == "parent" &&
                   Environment.GetEnvironmentVariable(replace) == "parent" &&
                   Environment.GetEnvironmentVariable(mode) == null, "Plan leaves parent environment intact");
            Expect(File.ReadAllText(ini) == original && Backups(ini).Length == 0, "Plan leaves settings intact");
            File.WriteAllText(ini, "[General]\nMode=unknown\n");
            Reject<InvalidDataException>(() => entry.Plan(), "unknown option value in launch environment");
            entry.ClearPrefixes = new[] { "" };
            entry.Options.Clear();
            Reject<InvalidDataException>(() => entry.Plan(), "empty removal prefix");
        }
        finally
        {
            Environment.SetEnvironmentVariable(remove, null);
            Environment.SetEnvironmentVariable(replace, null);
            Environment.SetEnvironmentVariable(keep, null);
        }
    }

    static string[] Backups(string path)
    {
        return Directory.GetFiles(folder, Path.GetFileName(path) + ".*.bak");
    }

    static void Settings()
    {
        string ini = Path.Combine(folder, "settings.ini");
        string other = Path.Combine(folder, "other.ini");
        string original = "[Other]\r\nMode=untouched\r\n[ GENERAL ] ; note\r\n  mode =  low \t# keep\r\nFlag=0; keep";
        string edited = original.Replace("  low ", "  high ").Replace("Flag=0", "Flag=1");
        File.WriteAllText(ini, original, new UTF8Encoding(false));
        File.WriteAllText(other, "[General]\nLevel=3\n");
        byte[] initialBytes = File.ReadAllBytes(ini);
        var entry = Sample();
        entry.Fixed = true;
        Option mode = Setting(ini, "Mode", "low", "high");
        Option flag = Setting(ini, "Flag", "0", "1");
        entry.Options.Add(mode);
        entry.Options.Add(flag);
        string[] before = { "low", "0" }, selected = { "high", "1" };
        Expect(mode.Read() == "low" && flag.Read() == "0", "Section, casing, comments and whitespace");
        Reject<InvalidDataException>(() => mode.ReadFrom(original + "\r\nMode=high"), "duplicate key");
        Reject<InvalidDataException>(() => mode.ReadFrom("[Other]\nMode=low"), "wrong section");
        Reject<InvalidDataException>(() => mode.ReadFrom("[General]\nMode= ; empty"), "empty setting");
        Reject<IOException>(() => Storage.ReadIni(program), "non-INI input");
        Storage.Apply(entry, before, before);
        Expect(Backups(ini).Length == 0 && initialBytes.SequenceEqual(File.ReadAllBytes(ini)), "No-op skips writes");
        Reject<InvalidDataException>(() => Storage.Apply(entry, before, new[] { "high", "2" }), "unsupported choice");
        Reject<IOException>(() => Storage.Apply(entry, new[] { "low", "2" }, selected), "stale expected value");
        Expect(Backups(ini).Length == 0 && initialBytes.SequenceEqual(File.ReadAllBytes(ini)), "Rejected batch leaves no partial edit");

        entry.Options.Add(Setting(other, "Level", "2", "3", "4"));
        Reject<IOException>(() => Storage.Apply(entry, new[] { "low", "0", "2" }, new[] { "high", "1", "4" }),
                            "concurrent edit in another file");
        Expect(initialBytes.SequenceEqual(File.ReadAllBytes(ini)) && File.ReadAllText(other) == "[General]\nLevel=3\n" &&
               Backups(ini).Length == 0 && Backups(other).Length == 0, "Preflight preserves both files on conflict");
        entry.Options.RemoveAt(2);
        Storage.Apply(entry, before, selected);
        Expect(File.ReadAllBytes(ini).SequenceEqual(Encoding.UTF8.GetBytes(edited)), "Only the selected values change");
        string backup = Backups(ini).Single();
        Expect(File.ReadAllBytes(backup).SequenceEqual(initialBytes), "One exact backup for two settings");
        Reject<IOException>(() => Storage.Apply(entry, before, new[] { "high", "0" }), "stale replay");
        Storage.Apply(entry, selected, before);
        Expect(Backups(ini).Length == 2 && File.ReadAllBytes(backup).SequenceEqual(initialBytes),
               "Successive saves retain separate backups");
        Expect(File.ReadAllBytes(ini).SequenceEqual(initialBytes), "Reverting restores exact data");
    }

    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--probe")
        {
            Console.WriteLine(Environment.CurrentDirectory + "|" + args[1]);
            return 0;
        }
        if (args.Length != 1 || !Path.IsPathRooted(args[0]) || Path.GetFullPath(args[0]) != args[0])
        {
            Console.Error.WriteLine("Supply one absolute test folder.");
            return 2;
        }
        try
        {
            folder = Path.Combine(args[0], "core-" + Guid.NewGuid().ToString("N"));
            Storage.Local(folder);
            Directory.CreateDirectory(folder);
            program = Path.Combine(folder, "Sample App.EXE");
            File.WriteAllText(program, "Inert fixture");
            Paths();
            RoundTrip();
            Requirements();
            EnvironmentScope();
            Settings();
            Expect(Directory.GetFiles(folder, "*.tmp", SearchOption.AllDirectories).Length == 0, "No leftover staging files");
            Console.WriteLine("Passed {0} core assertions.", passed);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("Failure after {0} checks. {1}", passed, error);
            return 1;
        }
    }
}
