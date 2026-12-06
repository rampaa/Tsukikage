using Tsukikage.Interop;

namespace Tsukikage;

internal sealed record MagpieInfo(nint WindowHandle, Rectangle SourceWindowRect, Rectangle WindowRect, float ScaleFactorX, float ScaleFactorY);
