namespace DeskPal.Core;

// Subscribes to several system change events one by one. Windows refuses some of them in an unpackaged run
// (AccessibilitySettings.HighContrastChanged throws 0x80070490), and one refusal must not stop the rest.
public static class SystemWatch
{
    // Returns how many subscriptions succeeded; each refusal is logged with its exception type and HRESULT.
    public static int SubscribeEach(Action<string> log, params (string Name, Action Subscribe)[] subscriptions)
    {
        var ok = 0;
        foreach (var (name, subscribe) in subscriptions)
        {
            try { subscribe(); ok++; }
            catch (Exception ex) { log($"system watch: {name} not available: {ErrorDetails.Describe(ex)}"); }
        }
        return ok;
    }
}
