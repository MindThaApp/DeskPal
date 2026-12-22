using Xunit;

namespace DeskPal.Core.Tests;

// A test copy (its own data root) must not leave a notification registration behind, and must not write the deskpal:
// link to the registry. Normal and Store runs stay exactly as they were.
public sealed class NotificationRegistrationPolicyTests
{
    [Theory]
    [InlineData(null, false, false)]
    [InlineData("", false, false)]
    [InlineData("   ", false, false)]
    [InlineData(@"C:\Users\x\AppData\Local\Temp\dp-test", false, true)]
    [InlineData(null, true, true)]
    [InlineData("", true, true)]
    public void Test_data_root_is_the_data_folder_switch_or_a_debug_run(string? dataDirVariable, bool debugRun, bool expected) =>
        Assert.Equal(expected, NotificationRegistrationPolicy.IsTestDataRoot(dataDirVariable, debugRun));

    [Fact]
    public void Normal_and_store_runs_register_and_unregister_as_before()
    {
        foreach (var packaged in new[] { false, true })
        {
            Assert.True(NotificationRegistrationPolicy.ShouldRegister(offscreen: false, testDataRoot: false));
            Assert.Equal(NotificationExit.Unregister, NotificationRegistrationPolicy.AtExit(offscreen: false, testDataRoot: false, packaged));
            Assert.True(NotificationRegistrationPolicy.ShouldRegisterProtocol(testDataRoot: false, packaged: false));
        }
        // The Store package declares the scheme in its manifest and writes nothing.
        Assert.False(NotificationRegistrationPolicy.ShouldRegisterProtocol(testDataRoot: false, packaged: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Test_copy_never_registers(bool offscreen)
    {
        Assert.False(NotificationRegistrationPolicy.ShouldRegister(offscreen, testDataRoot: true));
        Assert.False(NotificationRegistrationPolicy.ShouldRegisterProtocol(testDataRoot: true, packaged: false));
        Assert.False(NotificationRegistrationPolicy.ShouldRegisterProtocol(testDataRoot: true, packaged: true));
    }

    [Fact]
    public void Offscreen_never_registers_and_touches_nothing_at_exit()
    {
        Assert.False(NotificationRegistrationPolicy.ShouldRegister(offscreen: true, testDataRoot: false));
        Assert.Equal(NotificationExit.None, NotificationRegistrationPolicy.AtExit(offscreen: true, testDataRoot: true, packaged: false));
        Assert.Equal(NotificationExit.None, NotificationRegistrationPolicy.AtExit(offscreen: true, testDataRoot: false, packaged: false));
    }

    [Fact]
    public void Unpackaged_test_copy_removes_every_registration_at_exit()
    {
        Assert.Equal(NotificationExit.UnregisterAll, NotificationRegistrationPolicy.AtExit(offscreen: false, testDataRoot: true, packaged: false));
        // A packaged copy is registered by its manifest, which a test run must not take away.
        Assert.Equal(NotificationExit.None, NotificationRegistrationPolicy.AtExit(offscreen: false, testDataRoot: true, packaged: true));
    }
}
