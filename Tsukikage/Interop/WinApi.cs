using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Tsukikage.OCR;
using static Tsukikage.Interop.WinApi.NativeMethods;

namespace Tsukikage.Interop;

internal static partial class WinApi
{
    private static readonly WndProc s_wndProc = WindowProc; //

#pragma warning disable IDE1006 // Naming rule violation
    internal static partial class NativeMethods
    {
        // ReSharper disable InconsistentNaming

        private const string User32 = "user32.dll";
        private const string Kernel32 = "kernel32.dll";
        internal const uint WS_POPUP = 0x80000000;
        internal const uint WS_EX_TOOLWINDOW = 0x00000080;
        internal const uint WS_EX_NOACTIVATE = 0x08000000;
        internal const uint CF_UNICODETEXT = 13;
        internal const uint GMEM_MOVEABLE = 0x0002;
        internal const int WM_INPUT = 0x00FF;
        internal const int RIDEV_INPUTSINK = 0x00000100;

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam);

        [StructLayout(LayoutKind.Sequential)]
        internal struct RAWINPUTDEVICE : IEquatable<RAWINPUTDEVICE>
        {
            public ushort usUsagePage;
            public ushort usUsage;
            public int dwFlags;
            public nint hwndTarget;

            public readonly bool Equals(RAWINPUTDEVICE other)
            {
                return usUsagePage == other.usUsagePage
                    && usUsage == other.usUsage
                    && dwFlags == other.dwFlags
                    && hwndTarget == other.hwndTarget;
            }

            public override readonly bool Equals(object? obj)
            {
                return obj is RAWINPUTDEVICE other && Equals(other);
            }

            public override readonly int GetHashCode()
            {
                return HashCode.Combine(usUsagePage, usUsage, dwFlags, hwndTarget);
            }

            public static bool operator ==(RAWINPUTDEVICE left, RAWINPUTDEVICE right) => left.Equals(right);
            public static bool operator !=(RAWINPUTDEVICE left, RAWINPUTDEVICE right) => !left.Equals(right);
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MSG : IEquatable<MSG>
        {
            public nint hwnd;
            public uint message;
            public nint wParam;
            public nint lParam;
            public uint time;
            public Point pt;
            public uint lPrivate;

            public readonly bool Equals(MSG other)
            {
                return hwnd == other.hwnd
                    && message == other.message
                    && wParam == other.wParam
                    && lParam == other.lParam
                    && time == other.time
                    && lPrivate == other.lPrivate
                    && pt == other.pt;
            }

            public override readonly bool Equals(object? obj)
            {
                return obj is MSG other && Equals(other);
            }

            public override readonly int GetHashCode()
            {
                return HashCode.Combine(hwnd, message, wParam, lParam, time, pt, lPrivate);
            }

            public static bool operator ==(MSG left, MSG right) => left.Equals(right);
            public static bool operator !=(MSG left, MSG right) => !left.Equals(right);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct WNDCLASS : IEquatable<WNDCLASS>
        {
            public uint style;
            public nint lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public nint hInstance;
            public nint hIcon;
            public nint hCursor;
            public nint hbrBackground;
            public string? lpszMenuName;
            public string lpszClassName;

            public readonly bool Equals(WNDCLASS other)
            {
                return style == other.style
                    && lpfnWndProc == other.lpfnWndProc
                    && cbClsExtra == other.cbClsExtra
                    && cbWndExtra == other.cbWndExtra
                    && hInstance == other.hInstance
                    && hIcon == other.hIcon
                    && hCursor == other.hCursor
                    && hbrBackground == other.hbrBackground
                    && lpszMenuName == other.lpszMenuName
                    && lpszClassName == other.lpszClassName;
            }

            public override readonly bool Equals(object? obj)
            {
                return obj is WNDCLASS other && Equals(other);
            }

            public override readonly int GetHashCode()
            {
                return HashCode.Combine(style, lpfnWndProc, cbClsExtra, cbWndExtra, hInstance, hIcon, HashCode.Combine(hCursor, hbrBackground, lpszMenuName?.GetHashCode(StringComparison.Ordinal), lpszClassName.GetHashCode(StringComparison.Ordinal)));
            }

            public static bool operator ==(WNDCLASS left, WNDCLASS right) => left.Equals(right);
            public static bool operator !=(WNDCLASS left, WNDCLASS right) => !left.Equals(right);
        }

        // ReSharper disable UnusedMember.Global
        internal enum ChangeWindowMessageFilterExAction
        {
            Reset = 0,
            Allow = 1,
            Disallow = 2
        }
        // ReSharper restore UnusedMember.Global

        [LibraryImport(User32, EntryPoint = "OpenClipboard", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool OpenClipboard(nint hWndNewOwner);

        [LibraryImport(User32, EntryPoint = "CloseClipboard", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool CloseClipboard();

        [LibraryImport(User32, EntryPoint = "EmptyClipboard", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool EmptyClipboard();

        [LibraryImport(User32, EntryPoint = "SetClipboardData", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint SetClipboardData(uint uFormat, nint hMem);

        [LibraryImport(Kernel32, EntryPoint = "GlobalAlloc", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint GlobalAlloc(uint uFlags, nuint dwBytes);

        [LibraryImport(Kernel32, EntryPoint = "GlobalFree", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint GlobalFree(nint hMem);

        [LibraryImport(Kernel32, EntryPoint = "GlobalLock", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint GlobalLock(nint hMem);

        [LibraryImport(Kernel32, EntryPoint = "GlobalUnlock", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool GlobalUnlock(nint hMem);

        [LibraryImport(User32, EntryPoint = "RegisterRawInputDevices", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool RegisterRawInputDevices([In] RAWINPUTDEVICE[] pRawInputDevices, int uiNumDevices, int cbSize);

        [LibraryImport(User32, EntryPoint = "GetCursorPos", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool GetCursorPos(out Point lpPoint);

        [LibraryImport(User32, EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int RegisterWindowMessage(string lpString);

        [LibraryImport(User32, EntryPoint = "ChangeWindowMessageFilterEx", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static partial bool ChangeWindowMessageFilterEx(nint hWnd, int msg, ChangeWindowMessageFilterExAction action, nint changeInfo);

        [LibraryImport(User32, EntryPoint = "GetPropW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static partial nint GetPropW(nint hWnd, string lpString);

        [LibraryImport(User32, EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static partial nint FindWindowW(string? lpClassName, string? lpWindowName);

        [LibraryImport(User32, EntryPoint = "GetForegroundWindow")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static partial nint GetForegroundWindow();

        [LibraryImport(User32, EntryPoint = "GetWindowThreadProcessId", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static partial uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

        [LibraryImport(User32, EntryPoint = "WindowFromPoint", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static partial nint WindowFromPoint(Point point);

        [DllImport(User32, EntryPoint = "RegisterClassW", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
#pragma warning disable SYSLIB1054 // Use 'LibraryImportAttribute' instead of 'DllImportAttribute' to generate P/Invoke marshalling code at compile time
        internal static extern ushort RegisterClass(ref WNDCLASS lpWndClass);
#pragma warning restore SYSLIB1054 // Use 'LibraryImportAttribute' instead of 'DllImportAttribute' to generate P/Invoke marshalling code at compile time

        [LibraryImport(User32, EntryPoint = "CreateWindowExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint CreateWindowEx(uint dwExStyle, string lpClassName, string? lpWindowName, uint dwStyle, int x, int y, int nWidth, int nHeight, nint hWndParent, nint hMenu, nint hInstance, nint lpParam);

        [LibraryImport(User32, EntryPoint = "GetMessageW", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int GetMessage(out MSG lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

        [LibraryImport(User32, EntryPoint = "DispatchMessageW")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint DispatchMessage(ref MSG lpMsg);

        [LibraryImport(User32, EntryPoint = "TranslateMessage")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool TranslateMessage(ref MSG lpMsg);

        [LibraryImport(User32, EntryPoint = "DefWindowProcW")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint DefWindowProc(nint hWnd, uint msg, nint wParam, nint lParam);

        [LibraryImport(Kernel32, EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint GetModuleHandle(string? lpModuleName);

        [LibraryImport(Kernel32, EntryPoint = "AllocConsole", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool AllocConsole();

        // ReSharper restore InconsistentNaming
    }
#pragma warning restore IDE1006 // Naming rule violation

    public static nint CreateHiddenWindow()
    {
        WNDCLASS wc = new()
        {
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(s_wndProc),
            hInstance = GetModuleHandle(null),
            lpszClassName = "RawInputSinkWindow"
        };

        ushort atom = RegisterClass(ref wc);
        if (atom is 0)
        {
            int err = Marshal.GetLastWin32Error();
            throw new Win32Exception(err);
        }

        nint hwnd = CreateWindowEx(
            WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
            wc.lpszClassName,
            null,
            WS_POPUP,
            0, 0, 0, 0,
            0,
            0,
            wc.hInstance,
            0);

        if (hwnd is not 0)
        {
            return hwnd;
        }

        int error = Marshal.GetLastWin32Error();
        throw new Win32Exception(error);
    }

    public static int RegisterToWindowMessage(string messageName)
    {
        return RegisterWindowMessage(messageName);
    }

    private static bool ChangeWindowMessageFilter(nint windowHandle, int message, ChangeWindowMessageFilterExAction filterAction)
    {
        return ChangeWindowMessageFilterEx(windowHandle, message, filterAction, 0);
    }

    public static bool AllowWindowMessage(nint windowHandle, int message)
    {
        return ChangeWindowMessageFilter(windowHandle, message, ChangeWindowMessageFilterExAction.Allow);
    }

    public static nint GetProp(nint windowHandle, string lpString)
    {
        return GetPropW(windowHandle, lpString);
    }

    public static nint FindWindow(string lpClassName)
    {
        return FindWindowW(lpClassName, null);
    }

    public static nint GetWindowHandleFromPoint(Point point)
    {
        return WindowFromPoint(point);
    }

    private static nint WindowProc(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        if (msg is WM_INPUT)
        {
            if (GetCursorPos(out Point cursorPosition))
            {
                MouseMoveWorker.Signal(cursorPosition);
            }
        }
        else if (msg == MagpieUtils.MagpieScalingChangedWindowMessage)
        {
            MagpieUtils.SetMagpieInfo(wParam, lParam);
        }

        return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    public static void RegisterForRawMouseInput(nint hwnd)
    {
        RAWINPUTDEVICE[] devices =
        [
            new()
            {
                usUsagePage = 0x01, // Generic desktop controls
                usUsage     = 0x02, // Mouse
                dwFlags     = RIDEV_INPUTSINK,
                hwndTarget  = hwnd
            }
        ];

        if (!RegisterRawInputDevices(devices, devices.Length, Marshal.SizeOf<RAWINPUTDEVICE>()))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    public static unsafe bool SetClipboardText(string text)
    {
        nuint byteCount = ((nuint)text.Length + 1) * sizeof(char);
        nint hMem = GlobalAlloc(GMEM_MOVEABLE, byteCount);
        if (hMem is 0)
        {
            return false;
        }

        try
        {
            nint ptr = GlobalLock(hMem);
            if (ptr is 0)
            {
                return false;
            }

            Span<char> destination = new((void*)ptr, text.Length + 1);
            text.AsSpan().CopyTo(destination);
            destination[^1] = '\0';

            bool globalUnlockSucceeded = GlobalUnlock(hMem);
            if (!globalUnlockSucceeded && Marshal.GetLastWin32Error() is not 0)
            {
                return false;
            }

            const int sleepDuration = 10;
            const int maxAttempts = 10;
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                if (attempt > 0)
                {
                    Thread.Sleep(sleepDuration);
                }

                if (!OpenClipboard(Program.WindowHandle))
                {
                    continue;
                }

                try
                {
                    if (EmptyClipboard() && SetClipboardData(CF_UNICODETEXT, hMem) is not 0)
                    {
                        hMem = 0;
                        return true;
                    }
                }
                finally
                {
                    _ = CloseClipboard();
                }
            }

            return false;
        }
        finally
        {
            if (hMem is not 0)
            {
                _ = GlobalFree(hMem);
            }
        }
    }

    public static Process? GetProcessByWindowHandle(nint windowHandle)
    {
        uint threadId = GetWindowThreadProcessId(windowHandle, out uint pid);
        return threadId is not 0 && Process.TryGetProcessById((int)pid, out Process? process) ? process : null;
    }

    public static nint GetTopmostWindow()
    {
        return GetForegroundWindow();
    }

    public static void AttachConsole()
    {
        _ = AllocConsole();
    }

    public static void RunMessageLoop()
    {
        int result;
        while ((result = GetMessage(out MSG msg, 0, 0, 0)) > 0)
        {
            _ = TranslateMessage(ref msg);
            _ = DispatchMessage(ref msg);
        }

        if (result is -1)
        {
            int error = Marshal.GetLastWin32Error();
            Console.Error.WriteLine($"GetMessage failed with Win32 error {error}.");
        }
    }
}
