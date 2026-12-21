namespace DeskPal.Core.Tests;

// Finds the repository and its product sources for the tests that read the code.
internal static class TestRepo
{
    public static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("DeskPal.sln not found above " + AppContext.BaseDirectory);
    }

    public static string App(params string[] parts) => Path.Combine([Root(), "src", "DeskPal", .. parts]);

    public static string ReadApp(string file) => File.ReadAllText(App(file));

    // Product sources of the app project (xaml and cs), without build output.
    public static IEnumerable<string> AppSourceFiles() =>
        Directory.EnumerateFiles(App(), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
                && !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar));
}
