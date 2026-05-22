using ClaudeBlinker.Interop;

namespace ClaudeBlinker.Services;

public static class TaskbarPositioner
{
    internal static NativeMethods.RECT GetTaskbarRect()
    {
        var data = new NativeMethods.APPBARDATA
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.APPBARDATA>()
        };
        NativeMethods.SHAppBarMessage(NativeMethods.ABM_GETTASKBARPOS, ref data);
        return data.rc;
    }

    internal static (double Left, double Top, double Width, double Height) CalculateOverlayPosition(
        NativeMethods.RECT taskbar, int dotCount)
    {
        double dotWidth = dotCount * 22 + 10;
        if (dotWidth < 32) dotWidth = 32;

        // 하단 작업표시줄 기준 (Left 오프셋 200px — 시작 메뉴/검색창 피하기)
        double left = taskbar.Left + 200;
        double top = taskbar.Top + 4;
        double height = taskbar.Height - 8;

        return (left, top, dotWidth, height);
    }
}
