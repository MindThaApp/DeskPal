using System.Text.RegularExpressions;

namespace DeskPal.Core.Tests;

// Owner rule: test and harness code never injects mouse or keyboard input and never grabs the foreground.
// UI Automation patterns (Invoke, Value, Selection, ExpandCollapse) and in-app test hooks only.
public class NoInjectedInputTests
{
    // Built from parts so this file does not match its own scan.
    private static readonly string[] Banned =
    [
        "Send" + "Input", "SetCursor" + "Pos", "mouse" + "_event", "keybd" + "_event", "SetForeground" + "Window",
        "AllowSetForeground" + "Window", "BringWindow" + "ToTop", "SwitchToThis" + "Window", "Send" + "Keys", "LockSetForeground" + "Window",
    ];

    // Posting a key or mouse message to a window is injected input too.
    private static readonly Regex PostedInput = new(@"\bWm(KeyDown|KeyUp|Char|LButton\w*|RButton\w*|MouseMove)\b|\bWM_(KEYDOWN|KEYUP|CHAR|LBUTTON\w*|RBUTTON\w*|MOUSEMOVE)\b|\bVkEscape\b|\bVK_ESCAPE\b", RegexOptions.Compiled);

    private static IEnumerable<string> HarnessFiles()
    {
        var root = TestRepo.Root();
        foreach (var dir in new[] { "tests", "tools" })
        {
            var path = Path.Combine(root, dir);
            if (!Directory.Exists(path)) continue;
            foreach (var file in Directory.EnumerateFiles(path, "*.*", SearchOption.AllDirectories))
            {
                var rel = file[root.Length..];
                if (rel.Contains(@"\bin\") || rel.Contains(@"\obj\") || rel.EndsWith("NoInjectedInputTests.cs", StringComparison.OrdinalIgnoreCase)) continue;
                if (file.EndsWith(".cs") || file.EndsWith(".ps1") || file.EndsWith(".psm1") || file.EndsWith(".py") || file.EndsWith(".bat") || file.EndsWith(".cmd"))
                    yield return file;
            }
        }
    }

    [Fact]
    public void TestAndHarnessCode_NeverInjectsInput_OrTakesTheForeground()
    {
        var hits = new List<string>();
        var scanned = 0;
        foreach (var file in HarnessFiles())
        {
            scanned++;
            var text = File.ReadAllText(file);
            foreach (var name in Banned)
                if (text.Contains(name, StringComparison.OrdinalIgnoreCase)) hits.Add($"{Path.GetFileName(file)}: {name}");
            if (PostedInput.IsMatch(text)) hits.Add($"{Path.GetFileName(file)}: posted key or mouse message");
        }
        Assert.True(scanned >= 5, "The scan found almost no files: " + scanned);
        Assert.Empty(hits);
    }
}
