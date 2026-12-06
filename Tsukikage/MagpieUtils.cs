using Tsukikage.Interop;

namespace Tsukikage;

internal static class MagpieUtils
{
    private static MagpieInfo? s_magpieInfo;

    public static int MagpieScalingChangedWindowMessage { get; private set; } = -1;

    public static void Init()
    {
        SetMagpieInfo(GetMagpieWindowHandle());
    }

    public static void RegisterToMagpieScalingChangedMessage(nint windowHandle)
    {
        MagpieScalingChangedWindowMessage = WinApi.RegisterToWindowMessage("MagpieScalingChanged");
        _ = WinApi.AllowWindowMessage(windowHandle, MagpieScalingChangedWindowMessage);
    }

    private static int GetMagpieWindowLeftEdgePositionFromMagpie(nint windowHandle)
    {
        return (int)WinApi.GetProp(windowHandle, "Magpie.DestLeft");
    }

    private static int GetMagpieWindowRightEdgePositionFromMagpie(nint windowHandle)
    {
        return (int)WinApi.GetProp(windowHandle, "Magpie.DestRight");
    }

    private static int GetMagpieWindowTopEdgePositionFromMagpie(nint windowHandle)
    {
        return (int)WinApi.GetProp(windowHandle, "Magpie.DestTop");
    }

    private static int GetMagpieWindowBottomEdgePositionFromMagpie(nint windowHandle)
    {
        return (int)WinApi.GetProp(windowHandle, "Magpie.DestBottom");
    }

    private static int GetSourceWindowLeftEdgePositionFromMagpie(nint windowHandle)
    {
        return (int)WinApi.GetProp(windowHandle, "Magpie.SrcLeft");
    }

    private static int GetSourceWindowTopEdgePositionFromMagpie(nint windowHandle)
    {
        return (int)WinApi.GetProp(windowHandle, "Magpie.SrcTop");
    }

    private static int GetSourceWindowRightEdgePositionFromMagpie(nint windowHandle)
    {
        return (int)WinApi.GetProp(windowHandle, "Magpie.SrcRight");
    }

    private static int GetSourceWindowBottomEdgePositionFromMagpie(nint windowHandle)
    {
        return (int)WinApi.GetProp(windowHandle, "Magpie.SrcBottom");
    }

    /// <summary>
    /// Reads the latest complete state and checks that Magpie has not exited without sending a stop message.
    /// </summary>
    public static MagpieInfo? GetMagpieInfo()
    {
        MagpieInfo? info = Volatile.Read(ref s_magpieInfo);
        return info is not null && GetMagpieWindowHandle() == info.WindowHandle ? info : null;
    }

    private static nint GetMagpieWindowHandle()
    {
        return WinApi.FindWindow("Window_Magpie_967EB565-6F73-4E94-AE53-00CC42592A22");
    }

    public static Point GetMousePosition(Point mousePosition, MagpieInfo? info)
    {
        if (info is null || !info.WindowRect.Contains(mousePosition))
        {
            return mousePosition;
        }

        Point virtualMousePosition = new(float.ConvertToIntegerNative<int>(info.SourceWindowRect.X + ((mousePosition.X - info.WindowRect.X) / info.ScaleFactorX)),
            float.ConvertToIntegerNative<int>(info.SourceWindowRect.Y + ((mousePosition.Y - info.WindowRect.Y) / info.ScaleFactorY)));

        return !info.SourceWindowRect.Contains(virtualMousePosition) || WinApi.GetWindowHandleFromPoint(mousePosition) != info.WindowHandle
            ? mousePosition
            : virtualMousePosition;
    }

    public static bool IsMouseDirectlyOver(Point rawMousePosition, Point modifiedMousePosition, nint windowHandle, MagpieInfo? info)
    {
        if (WinApi.GetTopmostWindow() == windowHandle)
        {
            return true;
        }

        nint windowHandleAtPoint = WinApi.GetWindowHandleFromPoint(rawMousePosition);
        nint magpieWindowHandle = info?.WindowHandle ?? 0;
        return windowHandleAtPoint is not 0
                && (rawMousePosition == modifiedMousePosition
                    ? windowHandleAtPoint == windowHandle
                    : windowHandleAtPoint == magpieWindowHandle || WinApi.GetWindowHandleFromPoint(modifiedMousePosition) != magpieWindowHandle);
    }

    public static void SetMagpieInfo(nint wParam, nint lParam)
    {
        if (wParam is 0)
        {
            if (lParam is 0)
            {
                Volatile.Write(ref s_magpieInfo, null);
            }
        }
        else if (wParam is 1 or 2)
        {
            SetMagpieInfo(wParam is 1 ? lParam : Volatile.Read(ref s_magpieInfo)?.WindowHandle ?? 0);
        }
    }

    private static void SetMagpieInfo(nint magpieWindowHandle)
    {
        if (magpieWindowHandle is 0)
        {
            Volatile.Write(ref s_magpieInfo, null);
            return;
        }

        int magpieWindowTopEdgePosition = GetMagpieWindowTopEdgePositionFromMagpie(magpieWindowHandle);
        int magpieWindowBottomEdgePosition = GetMagpieWindowBottomEdgePositionFromMagpie(magpieWindowHandle);
        int magpieWindowLeftEdgePosition = GetMagpieWindowLeftEdgePositionFromMagpie(magpieWindowHandle);
        int magpieWindowRightEdgePosition = GetMagpieWindowRightEdgePositionFromMagpie(magpieWindowHandle);
        int magpieWindowWidth = magpieWindowRightEdgePosition - magpieWindowLeftEdgePosition;
        int magpieWindowHeight = magpieWindowBottomEdgePosition - magpieWindowTopEdgePosition;

        if (magpieWindowWidth <= 0 || magpieWindowHeight <= 0)
        {
            Volatile.Write(ref s_magpieInfo, null);
            return;
        }

        Rectangle magpieWindowRect = new(magpieWindowLeftEdgePosition, magpieWindowTopEdgePosition, magpieWindowWidth, magpieWindowHeight);

        int sourceWindowLeftEdgePosition = GetSourceWindowLeftEdgePositionFromMagpie(magpieWindowHandle);
        int sourceWindowTopEdgePosition = GetSourceWindowTopEdgePositionFromMagpie(magpieWindowHandle);
        int sourceWindowRightEdgePosition = GetSourceWindowRightEdgePositionFromMagpie(magpieWindowHandle);
        int sourceWindowBottomEdgePosition = GetSourceWindowBottomEdgePositionFromMagpie(magpieWindowHandle);
        int sourceWindowWidth = sourceWindowRightEdgePosition - sourceWindowLeftEdgePosition;
        int sourceWindowHeight = sourceWindowBottomEdgePosition - sourceWindowTopEdgePosition;
        if (sourceWindowWidth <= 0 || sourceWindowHeight <= 0)
        {
            Volatile.Write(ref s_magpieInfo, null);
            return;
        }

        Rectangle sourceWindowRect = new(sourceWindowLeftEdgePosition, sourceWindowTopEdgePosition, sourceWindowWidth, sourceWindowHeight);
        MagpieInfo info = new(magpieWindowHandle, sourceWindowRect, magpieWindowRect, (float)magpieWindowWidth / sourceWindowWidth, (float)magpieWindowHeight / sourceWindowHeight);
        Volatile.Write(ref s_magpieInfo, info);
    }
}
