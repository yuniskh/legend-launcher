using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("Legend")]
[assembly: AssemblyDescription("Graphics and play launcher")]
[assembly: AssemblyProduct("Legend")]

internal static class LegendApp
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            string mode = "";
            if (args.Length == 1 && args[0] == "--play") mode = " -Play";
            else if (args.Length == 1 && args[0] == "--smoke-test") mode = " -SmokeTest";
            else if (args.Length != 0) throw new ArgumentException("Use Legend.exe to open settings, or Legend.exe --play to play.");

            string root = AppDomain.CurrentDomain.BaseDirectory;
            string script = Path.Combine(root, "Legend", "Legend.ps1");
            if (!File.Exists(script)) throw new FileNotFoundException("Keep Legend.exe and the Legend folder together.");
            var start = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = "-NoLogo -NoProfile -STA -File \"" + script + "\"" + mode,
                WorkingDirectory = root,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            // A PowerShell 7 parent can pass module paths that exclude the Windows modules.
            string systemModules = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules");
            start.EnvironmentVariables["PSModulePath"] = systemModules;
            using (var child = Process.Start(start))
            {
                string error = child.StandardError.ReadToEnd();
                child.WaitForExit();
                if (child.ExitCode != 0)
                {
                    string message = String.IsNullOrWhiteSpace(error) ? "The launcher exited with code " + child.ExitCode + "." : error.Trim();
                    throw new InvalidOperationException(message.Substring(0, Math.Min(1400, message.Length)));
                }
                return 0;
            }
        }
        catch (Exception e)
        {
            if (args.Length == 1 && args[0] == "--smoke-test") return 1;
            MessageBox.Show(e.Message, "Legend", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
