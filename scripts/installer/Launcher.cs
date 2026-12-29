// Built with the .NET Framework compiler shipped with Windows. Keep this small:
// it must run even when the WinUI or self-contained runtime payload cannot load.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("木偶祈愿分析")]
[assembly: System.Reflection.AssemblyProduct("木偶祈愿分析")]
internal static class Launcher
{
    const string App = "GenshinGachaAnalyzer.WinUI.exe";
    const string Manifest = "files.sha256";
    const string Legacy = "legacy";
    static readonly string Root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
    static readonly string Versions = Path.Combine(Root, "versions");
    static readonly string Pointer = Path.Combine(Root, "current.json");
    static readonly bool Testing = !String.IsNullOrEmpty(Environment.GetEnvironmentVariable("MARIONETTE_VERIFY"));
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 32768 };

    public sealed class State
    {
        public string current { get; set; }
        public string previous { get; set; }
        public bool pending { get; set; }
        public string[] retired { get; set; }
    }

    static bool Slot(string value)
    {
        return value != null && Regex.IsMatch(value, @"\A[0-9]+\.[0-9]+\.[0-9]+-[0-9a-f]{32}\z");
    }

    static string DirectoryFor(string slot)
    {
        if (slot == Legacy) return Root;
        if (!Slot(slot)) throw new InvalidDataException();
        string path = Path.Combine(Versions, slot);
        RejectLink(Versions);
        RejectLink(path);
        return path;
    }

    static void RejectLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
    }

    static string Hash(Stream stream)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    static State ReadState()
    {
        if (!File.Exists(Pointer))
            return File.Exists(Path.Combine(Root, App)) ? new State { current = Legacy } : null;
        RejectLink(Pointer);
        if (new FileInfo(Pointer).Length > 32768) throw new InvalidDataException();
        State s = Json.Deserialize<State>(File.ReadAllText(Pointer));
        if (s == null || !(Slot(s.current) || s.current == Legacy) ||
            (s.previous != null && !Slot(s.previous) && s.previous != Legacy))
            throw new InvalidDataException();
        return s;
    }

    static void Save(State state)
    {
        string temporary = Pointer + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            byte[] data = Encoding.UTF8.GetBytes(Json.Serialize(state));
            using (var f = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                f.Write(data, 0, data.Length);
                f.Flush(true);
            }
            if (File.Exists(Pointer)) File.Replace(temporary, Pointer, null);
            else File.Move(temporary, Pointer);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    static IEnumerable<KeyValuePair<string, string>> Files(string directory)
    {
        string manifest = Path.Combine(directory, Manifest);
        RejectLink(manifest);
        foreach (string line in File.ReadLines(manifest, Encoding.UTF8))
        {
            if (line.Length < 67 || line.Substring(64, 2) != "  ") throw new InvalidDataException();
            string file = directory;
            foreach (string part in line.Substring(66).Split('/'))
            {
                if (String.IsNullOrEmpty(part) || part.TrimEnd(' ', '.') != part ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) != -1) throw new InvalidDataException();
                file = Path.Combine(file, part);
                if (File.Exists(file) || Directory.Exists(file)) RejectLink(file);
            }
            yield return new KeyValuePair<string, string>(file, line.Substring(0, 64));
        }
    }

    static bool Matches(KeyValuePair<string, string> entry)
    {
        using (var stream = File.OpenRead(entry.Key)) return Hash(stream) == entry.Value;
    }

    static void Validate(string slot)
    {
        string directory = DirectoryFor(slot);
        bool executable = false;
        foreach (var file in Files(directory))
        {
            if (!Matches(file)) throw new InvalidDataException();
            if (file.Key == Path.Combine(directory, App)) executable = true;
        }
        if (!executable) throw new InvalidDataException();
    }

    // Only retire previously recorded slots. Never recurse over the user's install
    // directory, legacy flat installation, or any file not in the package manifest.
    static bool Prune(string slot)
    {
        try
        {
            if (!Slot(slot) || !Directory.Exists(Path.Combine(Versions, slot))) return true;
            string directory = DirectoryFor(slot);
            var files = Files(directory).ToArray();
            if (files.Any(f => File.Exists(f.Key) && !Matches(f))) return false;
            File.Delete(Path.Combine(directory, App));
            var empty = new HashSet<string>();
            foreach (var file in files)
            {
                File.Delete(file.Key);
                for (var p = Path.GetDirectoryName(file.Key); p != directory; p = Path.GetDirectoryName(p))
                    empty.Add(p);
            }
            foreach (var path in empty.OrderByDescending(p => p.Length))
                if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path);
            File.Delete(Path.Combine(directory, Manifest));
            if (!Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory);
            return true;
        }
        catch (Exception) { return false; } // Locked files can wait for the next upgrade.
    }

    static void Activate(string slot)
    {
        State old = ReadState();
        if (old != null && old.current == slot) return;
        // A second upgrade before first launch must not displace a known-good copy.
        string previous = old == null ? null : old.pending && old.previous != null ? old.previous : old.current;
        var retired = old == null ? new string[0] :
            (old.retired ?? new string[0]).Concat(new[] { old.current, old.previous })
            .Where(s => Slot(s) && s != previous && s != slot).Distinct().ToArray();
        Save(new State { current = slot, previous = previous, pending = true, retired = retired });
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int mode);

    static bool HandOff(string slot)
    {
        string requested = Path.Combine(Root, App);
        if (slot != Legacy) requested = Path.Combine(Versions, slot, App);
        int session = Process.GetCurrentProcess().SessionId;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(App)))
        using (process)
        {
            string path;
            try
            {
                if (process.SessionId != session) continue;
                path = process.MainModule.FileName;
            }
            catch (InvalidOperationException) { continue; }
            catch (System.ComponentModel.Win32Exception) { continue; }
            string directory = Path.GetDirectoryName(path);
            bool legacy = String.Equals(directory, Root, StringComparison.OrdinalIgnoreCase);
            if (!legacy && !(String.Equals(Path.GetDirectoryName(directory), Versions, StringComparison.OrdinalIgnoreCase)
                              && Slot(Path.GetFileName(directory)))) continue;
            if (process.HasExited) continue;
            if (String.Equals(requested, path, StringComparison.OrdinalIgnoreCase))
            {
                var window = process.MainWindowHandle;
                if (IsIconic(window)) ShowWindowAsync(window, 9);
                if (!Testing) SetForegroundWindow(window);
                return false;
            }
            if (legacy)
            {
                // Old builds have no way of reporting a sync in progress.
                if (Testing || MessageBox.Show("新版已安装。请确认旧版没有在同步或导入，再点击「确定」关闭旧版并打开新版。取消后可稍后从原入口启动。",
                    "木偶祈愿分析", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
                    return false;
                if (!process.CloseMainWindow() && !process.HasExited) return false;
            }
            else
            {
                EventWaitHandle request;
                if (!EventWaitHandle.TryOpenExisting(@"Local\Muou.Switch." + process.Id, out request))
                {
                    if (process.WaitForExit(1500)) continue;
                    throw new IOException();
                }
                using (request) request.Set();
            }
            // No forced termination. An import or sync can take several minutes.
            process.WaitForExit();
        }
        return true;
    }

    static Process Start(string slot, bool restored)
    {
        string dir = DirectoryFor(slot);
        string path = Path.Combine(dir, App);
        if (!File.Exists(path)) return null;
        RejectLink(path);
        var info = new ProcessStartInfo(path) { WorkingDirectory = dir, UseShellExecute = false };
        string signal = @"Local\Muou.Ready." + Guid.NewGuid().ToString("N");
        using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, signal))
        {
            info.EnvironmentVariables["MARIONETTE_READY"] = signal;
            if (restored) info.EnvironmentVariables["MARIONETTE_RESTORED"] = "1";
            var app = Process.Start(info);
            for (int i = 0; i < 450; i++)
            {
                if (ready.WaitOne(100) || (slot == Legacy && app.MainWindowHandle != IntPtr.Zero))
                {
                    if (!app.WaitForExit(450)) return app;
                }
                if (app.HasExited) { app.Dispose(); return null; }
                app.Refresh();
            }
            // A slow but living instance may own the archive. Never run a second
            // version beside it. Leave pending set so the next start can retry.
            app.Dispose();
            throw new TimeoutException();
        }
    }

    static Process TryStart(string slot, bool restored)
    {
        try { return Start(slot, restored); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }

    static Process Launch()
    {
        State state = ReadState();
        if (state == null) throw new InvalidDataException();
        if (!HandOff(state.current)) return null;
        var process = TryStart(state.current, false);
        if (process == null)
        {
            if (state.previous == null || state.previous == state.current) throw new IOException();
            process = TryStart(state.previous, true);
            if (process == null) throw new IOException();
            string failed = state.current;
            state.current = state.previous;
            state.previous = null;
            state.pending = false;
            state.retired = (state.retired ?? new string[0]).Concat(new[] { failed }).Where(Slot).Distinct().ToArray();
            Save(state);
        }
        else if (state.pending)
        {
            state.pending = false;
            Save(state);
            if (state.retired != null && state.retired.Length != 0)
            {
                state.retired = state.retired.Where(s => s != state.current && s != state.previous && !Prune(s)).ToArray();
                Save(state);
            }
        }
        return process;
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            bool install = args.Length == 2 && (args[0] == "--check" || args[0] == "--activate") && Slot(args[1]);
            if (args.Length != 0 && !install) return 2;
            if (install && args[0] == "--check") { Validate(args[1]); return 0; }
            Process child;
            string key = Hash(new MemoryStream(Encoding.UTF8.GetBytes(Root.ToUpperInvariant())));
            using (var gate = new Mutex(false, @"Local\Muou.Start." + key))
            {
                try { if (!gate.WaitOne(install ? 45000 : 1000)) return install ? 3 : 0; }
                catch (AbandonedMutexException) { }
                try
                {
                    if (install) { Activate(args[1]); return 0; }
                    child = Launch();
                }
                finally { gate.ReleaseMutex(); }
            }
            if (child == null) return 0;
            using (child)
            {
                if (!Testing) return 0;
                child.WaitForExit();
                return child.ExitCode;
            }
        }
        catch (Exception ex)
        {
            if (args.Length == 0 && !Testing)
                MessageBox.Show(ex is TimeoutException ? "窗口仍在启动。为保护档案，未同时打开其他版本。" :
                    "暂时无法启动木偶。请先退出旧版，或重新运行安装包修复程序文件。无需清空祈愿档案。",
                    "木偶祈愿分析", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }
}
