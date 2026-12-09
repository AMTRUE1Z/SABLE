using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using SableSetup.Steps;

namespace SableSetup.Services;

sealed class PushToTalk : IDisposable
{
    const int WhKeyboardLl = 13;
    const int WmKeyDown = 0x0100;
    const int WmKeyUp = 0x0101;
    const int WmSysKeyDown = 0x0104;
    const int WmSysKeyUp = 0x0105;
    const int LlkhfUp = 0x80;

    readonly Dispatcher _dispatcher;
    readonly LowLevelKeyboardProc _proc;
    readonly PttOverlay _overlay;
    IntPtr _hook;
    Action<int>? _rebind;
    bool _held;
    bool _disposed;

    public PushToTalk()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        _proc = Hook;
        _overlay = new PttOverlay();
        _overlay.SourceInitialized += (_, _) => _overlay.PlaceOnPrimary();
    }

    public int VirtualKey { get; set; } = 0xA3;

    public void Start()
    {
        if (_hook != IntPtr.Zero)
            return;
        _hook = SetWindowsHookEx(WhKeyboardLl, _proc, IntPtr.Zero, 0);
    }

    public void ArmRebind(Action<int> onChosen) => _rebind = onChosen;

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _held = false;
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }

        _overlay.Close();
    }

    public static string Describe(int virtualKey) => virtualKey switch
    {
        0xA2 => "Left Ctrl",
        0xA3 => "Right Ctrl",
        0xA0 => "Left Shift",
        0xA1 => "Right Shift",
        0xA4 => "Left Alt",
        0xA5 => "Right Alt",
        0x20 => "Space",
        0x1B => "Escape",
        _ => KeyInterop.KeyFromVirtualKey(virtualKey).ToString()
    };

    IntPtr Hook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && !_disposed)
        {
            var info = Marshal.PtrToStructure<KeyboardHook>(lParam);
            int message = wParam.ToInt32();
            bool up = (info.Flags & LlkhfUp) != 0 || message is WmKeyUp or WmSysKeyUp;
            bool down = !up && message is WmKeyDown or WmSysKeyDown;
            int vk = (int)info.VkCode;

            if (down && _rebind != null)
            {
                var chosen = _rebind;
                _rebind = null;
                _dispatcher.BeginInvoke(() => chosen(vk));
            }
            else if (vk == VirtualKey)
            {
                if (down && !_held)
                {
                    _held = true;
                    _dispatcher.BeginInvoke(Show);
                }
                else if (up && _held)
                {
                    _held = false;
                    _dispatcher.BeginInvoke(Hide);
                }
            }
        }

        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    void Show()
    {
        if (_disposed)
            return;
        _overlay.Present();
    }

    void Hide() => _overlay.Dismiss();

    delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    struct KeyboardHook
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr Extra;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc proc, IntPtr module, uint threadId);

    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hook, int nCode, IntPtr wParam, IntPtr lParam);
}
