namespace DeskPal.Core;

public enum NotificationExit { None, Unregister, UnregisterAll }

// What a run registers with Windows (notification activator, deskpal: link) and what it removes at exit.
// A test copy (its own data root) registers nothing, so nothing of it outlives the run. Normal and Store runs are unchanged.
public static class NotificationRegistrationPolicy
{
    // DESKPAL_DEBUG_DATA_DIR names a data root of its own, or a debug run keeps its own data folder.
    public static bool IsTestDataRoot(string? dataDirVariable, bool debugRun) =>
        debugRun || !string.IsNullOrWhiteSpace(dataDirVariable);

    public static bool ShouldRegister(bool offscreen, bool testDataRoot) => !offscreen && !testDataRoot;

    public static NotificationExit AtExit(bool offscreen, bool testDataRoot, bool packaged) =>
        offscreen ? NotificationExit.None
        // An unpackaged test copy clears every registration of its own, including one an earlier build may have left.
        // A packaged copy is registered by its manifest, which a test run must not take away.
        : testDataRoot ? (packaged ? NotificationExit.None : NotificationExit.UnregisterAll)
        : NotificationExit.Unregister;

    // The Store package declares the scheme in its manifest; a test copy writes nothing to the registry.
    public static bool ShouldRegisterProtocol(bool testDataRoot, bool packaged) => !testDataRoot && !packaged;
}
