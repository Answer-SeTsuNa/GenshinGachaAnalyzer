using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Security.Cryptography;
using System.Windows.Interop;
using GenshinGachaAnalyzer.WPF.ViewModels;
using GenshinGachaAnalyzer.WPF.Views;

namespace GenshinGachaAnalyzer.WPF.Infrastructure;

// 沿用旧版的档案锁。只向同一桌面、同一档案的主窗口发消息，不按标题或进程名关闭窗口。
internal sealed class InstanceGate(string directory, bool isolated = false) : IDisposable
{
    private readonly string _name = @"Local\GenshinGachaAnalyzer-" +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(directory + Environment.UserName)))[..20];
    private static readonly uint Request = RegisterWindowMessage("GenshinGachaAnalyzer.RequestWindow.v1");
    private const int Replacing = 1, Busy = 2;
    private Mutex? _lock;

    public bool Enter()
    {
        var unresponsive = Stopwatch.StartNew();
        while (true)
        {
            var gate = new Mutex(false, _name, out bool created);
            if (created) { _lock = gate; return true; }
            gate.Dispose(); // 不能在等待旧进程退出时自己持有同一把锁。
            nint main = 0;
            EnumWindows((hwnd, _) =>
            {
                if (GetProp(hwnd, _name) == 0) return true;
                main = hwnd;
                return false;
            }, 0);
            if (main != 0)
            {
                if (SendMessageTimeout(main, Request, Environment.ProcessId, 0, 2, 1500, out var reply) != 0)
                {
                    if (reply == 0) { Activate(main); return false; }
                    // 正在导入或等待用户完成登录时，保留交接请求，直到原窗口空闲。
                    if (reply == Busy) unresponsive.Restart();
                }
            }
            if (unresponsive.Elapsed.TotalSeconds >= 65) return false;
            Thread.Sleep(main == 0 ? 100 : 500);
        }
    }

    public void Attach(MainWindow window, MainViewModel model)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var source = HwndSource.FromHwnd(handle)!;
        bool closing = false;
        nint HandleMessage(nint hwnd, int message, nint sender, nint data, ref bool handled)
        {
            if (message != Request) return 0;
            handled = true;
            if (!IsUpgrade((int)sender)) return 0;
            if (closing) return Replacing;
            if (!IsWindowEnabled(hwnd) || !model.CanRestart || window.OwnedWindows.Count != 0) return Busy;
            closing = true;
            window.Dispatcher.BeginInvoke(new Action(() =>
            {
                // 不在跨进程消息中同步关闭。重新检查，避免触发普通关闭时的取消同步行为。
                if (model.CanRestart && IsWindowEnabled(hwnd) && window.OwnedWindows.Count == 0) window.Close();
                closing = false;
            }));
            return Replacing;
        }
        source.AddHook(HandleMessage);
        if (Request == 0 || !SetProp(handle, _name, 1)) throw new Win32Exception();
        window.Closed += (_, _) => { RemoveProp(handle, _name); source.RemoveHook(HandleMessage); };
    }

    private static bool IsUpgrade(int sender)
    {
        try
        {
            using var other = Process.GetProcessById(sender);
            var file = other.MainModule?.FileVersionInfo;
            return file?.ProductName == "木偶祈愿分析" &&
                   Path.GetFileName(file.FileName).Equals(Path.GetFileName(Environment.ProcessPath), StringComparison.OrdinalIgnoreCase) &&
                   Version.TryParse(file.FileVersion, out var version) && version > typeof(App).Assembly.GetName().Version;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }

    private void Activate(nint main)
    {
        if (IsIconic(main)) ShowWindowAsync(main, isolated ? 4 : 9); // 隔离验证不抢焦点。
        if (!isolated) SetForegroundWindow(IsWindowEnabled(main) ? main : GetLastActivePopup(main));
    }

    public void Dispose() => _lock?.Dispose();

    private delegate bool WindowCallback(nint window, nint data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool SetProp(nint hwnd, string name, nint value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint GetProp(nint hwnd, string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint RemoveProp(nint hwnd, string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint SendMessageTimeout(nint hwnd, uint message, nint sender, nint data, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetLastActivePopup(nint hwnd);
}
