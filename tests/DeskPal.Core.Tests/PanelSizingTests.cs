using Xunit;

namespace DeskPal.Core.Tests;

// The tray panels size their window, read back what they got and go again. Whatever Windows answers, that has to end.
public class PanelSizingTests
{
    // Stands in for the window: Answer turns the asked size into the outer size and the frame it really has.
    private sealed class Host(Func<int, int, int, (int OuterW, int OuterH, int FrameW, int FrameH)> answer)
    {
        private const int Cap = 60;

        public readonly PanelSizing Sizing = new();
        public int ContentHeight = 500;
        public int Room = 1000;
        public int Moves;
        public int OuterW, OuterH, ClientW, ClientH;

        public void Layout()
        {
            Sizing.BeginLayout();
            int w, h;
            do
            {
                w = 340;
                h = Math.Min(ContentHeight + Sizing.FrameHeight, Room);
                Moves++;
                var (ow, oh, fw, fh) = answer(Moves, w, h);
                (OuterW, OuterH, ClientW, ClientH) = (ow, oh, ow - fw, oh - fh);
            }
            while (Sizing.AnotherPass(w, h, OuterW, OuterH, ClientW, ClientH) && Moves < Cap);
        }
    }

    [Fact]
    public void FirstLayout_LearnsTheFrame_AndTheClientAreaHoldsTheWholeContent()
    {
        var host = new Host((_, w, h) => (w, h, 14, 7));
        host.Layout();
        Assert.Equal(2, host.Moves);
        Assert.Equal(500, host.ClientH);

        host.Layout();
        Assert.Equal(3, host.Moves);
    }

    [Fact]
    public void FrameThatAlternates_EndsAfterAFewPasses()
    {
        var host = new Host((n, w, h) => (w, h, 14, n % 2 == 0 ? 7 : 11));
        host.Layout();
        Assert.InRange(host.Moves, 1, PanelSizing.MaxPasses);
    }

    [Fact]
    public void WindowsAlwaysChangesTheSize_EndsAfterAFewPasses()
    {
        var host = new Host((n, w, h) => (w + n, h + n, 14, 7));
        host.Layout();
        Assert.InRange(host.Moves, 1, PanelSizing.MaxPasses);
    }

    // The move lands on a monitor with another scale: Windows rescales the window once, the next request sticks.
    [Fact]
    public void MoveToAMonitorWithAnotherScale_EndsAtTheAskedSize()
    {
        var host = new Host((n, w, h) => n == 1 ? (w * 3 / 2, h * 3 / 2, 14, 7) : (w, h, 14, 7));
        host.Layout();
        Assert.Equal(2, host.Moves);
        Assert.Equal((340, 507, 500), (host.OuterW, host.OuterH, host.ClientH));
    }
}
