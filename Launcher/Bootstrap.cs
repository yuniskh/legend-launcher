using System;
using System.Diagnostics;
using System.IO;

using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Legends Launcher")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyProduct("Legends Launcher")]
[assembly: AssemblyDescription("Legends Launcher for VODKA 0.9.0, FasterMP and LARP City 1.4 RC2")]
[assembly: AssemblyVersion("1.6.11.0")]

internal static class LegendsLauncher
{
    // Tests load the assembly without entering Main. They can only inspect launch plans.
    internal static bool CanLaunch {get;private set;}
    private static readonly Assembly ThisAssembly = typeof(LegendsLauncher).Assembly;

    internal static Stream Resource(string name)
    {
        Stream stream = ThisAssembly.GetManifestResourceStream(name);
        if (stream == null) throw new InvalidDataException("Missing embedded resource: " + name);
        return stream;
    }

    internal static void WriteAtomic(string destination, Stream source)
    {
        string parent = Path.GetDirectoryName(destination);
        Directory.CreateDirectory(parent);
        string temp = Path.Combine(parent, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (FileStream file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                source.CopyTo(file);
            if (File.Exists(destination)) File.Replace(temp, destination, null);
            else File.Move(temp, destination);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static FileStream LockInstallation(string home)
    {
        string path = Path.Combine(home, ".install.lock");
        Stopwatch clock = Stopwatch.StartNew();
        while (true)
        {
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException)
            {
                if (clock.Elapsed.TotalSeconds >= 30) throw;
                Thread.Sleep(150);
            }
        }
    }

    [STAThread]
    private static int Main(string[] args) {
        try {
            if(args.Length!=0) throw new ArgumentException("Open Legends Launcher without arguments.");
            System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.SystemDefault;
            string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Legends Portable");
            Directory.CreateDirectory(home);
            var config=new LauncherConfig(home);
            var app=new System.Windows.Application();
            CanLaunch=true;
            return app.Run(new LauncherScreen(config).Window);
        } catch(Exception error){
            MessageBox.Show(error.Message,"Legends Launcher",MessageBoxButtons.OK,MessageBoxIcon.Error);
            return 1;
        }
    }
}
