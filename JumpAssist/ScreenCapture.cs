using System.Drawing;

namespace JumpAssist;

internal sealed class ScreenCapture
{
    public static Bitmap? CaptureWindow(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero)
            return null;

        if (!NativeMethods.GetClientRect(hWnd, out var rect))
            return null;

        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
            return null;

        IntPtr windowDc = NativeMethods.GetDC(hWnd);
        IntPtr compatibleDc = NativeMethods.CreateCompatibleDC(windowDc);
        IntPtr bitmap = NativeMethods.CreateCompatibleBitmap(windowDc, width, height);
        IntPtr oldBitmap = NativeMethods.SelectObject(compatibleDc, bitmap);

        bool ok = NativeMethods.BitBlt(compatibleDc, 0, 0, width, height,
            windowDc, 0, 0, 0x00CC0020);

        NativeMethods.SelectObject(compatibleDc, oldBitmap);
        NativeMethods.DeleteDC(compatibleDc);
        NativeMethods.ReleaseDC(hWnd, windowDc);

        if (!ok)
        {
            NativeMethods.DeleteObject(bitmap);
            return null;
        }

        var result = Image.FromHbitmap(bitmap);
        NativeMethods.DeleteObject(bitmap);
        return result;
    }
}