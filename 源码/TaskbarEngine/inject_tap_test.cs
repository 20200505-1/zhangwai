using System;
using System.Runtime.InteropServices;

static class InjectTapTest {
    delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int idHook, IntPtr lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string path);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)] static extern IntPtr GetProcAddress(IntPtr hMod, string name);

    static int Main(string[] args) {
        string dll = args.Length > 0 ? args[0] : @"C:\Users\admin\Doubao\chats\2026-12-22\new-chat\掌外\engine\taskbar\ZweiTaskbarTap.dll";
        IntPtr tray = FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) { Console.WriteLine("Shell_TrayWnd not found"); return 2; }
        uint pid; uint tid = GetWindowThreadProcessId(tray, out pid);
        Console.WriteLine("tray=0x{0:X} tid={1} explorerPid={2}", tray.ToInt64(), tid, pid);
        IntPtr hMod = LoadLibrary(dll);
        if (hMod == IntPtr.Zero) { Console.WriteLine("LoadLibrary failed {0}", Marshal.GetLastWin32Error()); return 3; }
        IntPtr proc = GetProcAddress(hMod, "ZweiTapHookProc");
        if (proc == IntPtr.Zero) { Console.WriteLine("GetProcAddress failed"); return 4; }
        IntPtr hook = SetWindowsHookEx(4, proc, hMod, tid);
        Console.WriteLine("SetWindowsHookEx hook=0x{0:X} err={1}", hook.ToInt64(), Marshal.GetLastWin32Error());
        if (hook == IntPtr.Zero) return 5;
        IntPtr res;
        for (int i = 0; i < 20; i++) {
            SendMessageTimeout(tray, 0, IntPtr.Zero, IntPtr.Zero, 0, 1000, out res);
            System.Threading.Thread.Sleep(150);
        }
        UnhookWindowsHookEx(hook);
        Console.WriteLine("unhooked");
        return 0;
    }
}