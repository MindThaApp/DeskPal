using System.Runtime.InteropServices;
using DeskPal.Core;

namespace DeskPal;

public enum BusyKind { None, DoNotDisturb, FullScreen }

public interface IBusyStateProvider
{
    BusyKind Kind();
}

public sealed class ShellBusyStateProvider : IBusyStateProvider
{
    // QUNS_BUSY (2), QUNS_RUNNING_D3D_FULL_SCREEN (3) and QUNS_PRESENTATION_MODE (4) are a full-screen app;
    // QUNS_QUIET_TIME (6) is Focus Assist / Do Not Disturb.
    public BusyKind Kind() =>
        SHQueryUserNotificationState(out var state) != 0 ? BusyKind.None
            : state is 2 or 3 or 4 ? BusyKind.FullScreen
            : state is 6 ? BusyKind.DoNotDisturb
            : BusyKind.None;

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
}
