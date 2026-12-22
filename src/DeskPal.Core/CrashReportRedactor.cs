using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DeskPal.Core;

/// <summary>
/// Removes personal details from crash-report and feedback text before it leaves the device:
/// <list type="bullet">
/// <item>local, network, <c>file://</c>, Unix home (<c>/Users/&lt;name&gt;</c>, <c>/home/&lt;name&gt;</c>), JSON-escaped UNC,
/// and relative backslash paths become <c>&lt;path&gt;</c>, while Windows and Program Files roots and deterministic build
/// source-map paths (<c>/_/</c>, <c>/_p/</c>) stay intact;</item>
/// <item>standalone OneDrive organisation names (<c>OneDrive - Contoso Corp</c>) become <c>OneDrive</c>;</item>
/// <item>device names, serial numbers, volume labels, bare/quoted user file names, email addresses, IPv4/IPv6 addresses,
/// bearer tokens, and user, machine and domain names become placeholders;</item>
/// <item>exception types, module and package names, line numbers, assembly versions, web addresses and ordinary quoted words stay intact.</item>
/// </list>
/// Running it again over its own output changes nothing, and processing runs in linear time.
/// </summary>
public sealed partial class CrashReportRedactor
{
    public const string PathToken = "<path>";
    public const string FileToken = "<file>";
    public const string DeviceToken = "<device>";
    public const string SerialToken = "<serial>";
    public const string LabelToken = "<label>";
    public const string UserToken = "<user>";
    public const string MachineToken = "<machine>";
    public const string PcToken = MachineToken;
    public const string DomainToken = "<domain>";
    public const string EmailToken = "<email>";
    public const string IpToken = "<ip>";
    public const string AppToken = "<app>";
    public const string ProfileToken = "%USERPROFILE%";

    private const int MaxRemembered = 128;
    private static readonly ConcurrentDictionary<string, Regex> Labels = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, Regex> Serials = new(StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> GenericLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        "Local Disk", "New Volume", "Windows", "OS", "System", "System Reserved", "Recovery", "Data", "Removable Disk",
        "USB Drive", "Boot", "EFI", "ESP", "Basic data partition",
    };

    private static readonly string[] BuiltInKeptFolderNames =
    [
        "Windows",
        "Program Files",
        "Program Files (x86)",
    ];

    private const string DocumentExtensions =
        "jpe?g|jfif|png|gif|bmp|tiff?|heic|heif|webp|avif|raw|cr2|cr3|nef|arw|dng|orf|rw2|raf|srw|psd|svg|ico|" +
        "mp4|mov|avi|mkv|wmv|m4v|3gp|mts|m2ts|mpe?g|webm|flv|mp3|wav|flac|aac|m4a|ogg|opus|wma|aiff?|" +
        "docx?|xlsx?|pptx?|pdf|txt|rtf|odt|ods|odp|csv|md|pages|numbers|key|epub|" +
        "zip|rar|7z|tar|gz|vhdx?|img|iso|bak|eml|msg|pst|ost|kdbx|sqlite|db|json|xml|ini|log|tmp|ics";

    private const RegexOptions IgnoreCaseInvariant = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex QuotedFileNamePattern = new(
        @"(?<![\p{L}\p{N}_<>%])(?<q>['""])[^'""\r\n\\/:*?<>|]{1,180}\.(?<ext>" + DocumentExtensions + @")\k<q>",
        IgnoreCaseInvariant);

    private static readonly Regex CurlyQuotedFileNamePattern = new(
        @"(?<![\p{L}\p{N}_<>%])(?:(?<q>\u2018)[^\u2019\r\n\\/:*?<>|]{1,180}\.(?<ext>" + DocumentExtensions + @")(?<cq>\u2019)|(?<q>\u201C)[^\u201D\r\n\\/:*?<>|]{1,180}\.(?<ext>" + DocumentExtensions + @")(?<cq>\u201D))",
        IgnoreCaseInvariant);

    private static readonly Regex BareFileNamePattern = new(
        @"(?<![\p{L}\p{N}_.<\-/:\\~%>])(?!System\.|Microsoft\.|Windows\.|WinRT\.|Sentry\.)[\p{L}\p{N}_\-+()\[\]~!#&@,]{1,64}(?:\.[\p{L}\p{N}_\-+()\[\]~!#&@,]{1,64}){0,8}\.(?<ext>" + DocumentExtensions + @")(?![\p{L}\p{N}_.])",
        IgnoreCaseInvariant);

    private readonly string[] _keptRoots;
    private readonly Regex? _user;
    private readonly Regex? _machine;
    private readonly Regex? _domain;

    public CrashReportRedactor(string? userName, string? machineName)
        : this(userName, machineName, domainName: null)
    {
    }

    public CrashReportRedactor(string? userName, string? machineName, string? domainName)
    {
        _keptRoots = [];
        _user = WordPattern(userName, 2);
        _machine = WordPattern(machineName, 2);
        _domain = string.Equals(domainName?.Trim(), machineName?.Trim(), StringComparison.OrdinalIgnoreCase)
            ? null
            : WordPattern(domainName, 2);
    }

    public CrashReportRedactor(
        string? userProfile,
        string? userName,
        string? machineName,
        string? appDirectory,
        IEnumerable<string>? keptRoots = null)
    {
        _keptRoots = [.. (keptRoots ?? [])
            .Where(static r => !string.IsNullOrWhiteSpace(r))
            .Select(static r => r.Trim().TrimEnd('\\', '/'))];

        // Support callers that pass only userProfile (or leave userName blank): extract the profile folder leaf when it is a path.
        var effectiveUser = !string.IsNullOrWhiteSpace(userName)
            ? userName
            : ExtractProfileUserName(userProfile);

        _user = WordPattern(effectiveUser, 2);
        _machine = WordPattern(machineName, 2);
        _domain = null;
        _ = appDirectory;
    }

    /// <summary>For this PC: its user name, PC name, domain name, and standard Windows/Program Files roots.</summary>
    public static CrashReportRedactor ForThisPc() => ForThisPc(appDirectory: null);

    /// <summary>For this PC: its profile, user name, machine name, app folder, and Windows/Program Files roots.</summary>
    public static CrashReportRedactor ForThisPc(string? appDirectory)
    {
        string? domain;
        try { domain = Environment.UserDomainName; }
        catch (Exception ex) when (ex is PlatformNotSupportedException or InvalidOperationException) { domain = null; }

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var keptRoots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        };

        var redactor = new CrashReportRedactor(userProfile, Environment.UserName, Environment.MachineName, appDirectory, keptRoots);
        if (!string.IsNullOrWhiteSpace(domain) && !string.Equals(domain.Trim(), Environment.MachineName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return new CrashReportRedactor(
                userProfile,
                Environment.UserName,
                Environment.MachineName,
                appDirectory,
                keptRoots,
                domain);
        }

        return redactor;
    }

    private CrashReportRedactor(
        string? userProfile,
        string? userName,
        string? machineName,
        string? appDirectory,
        IEnumerable<string>? keptRoots,
        string? domainName)
        : this(userProfile, userName, machineName, appDirectory, keptRoots)
    {
        _domain = string.Equals(domainName?.Trim(), machineName?.Trim(), StringComparison.OrdinalIgnoreCase)
            ? null
            : WordPattern(domainName, 2);
    }

    /// <summary>Remembers a volume label the app has read, so it is replaced in reports. Generic labels are skipped.</summary>
    public static void RememberLabel(string? label)
    {
        var trimmed = label?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length < 2 || GenericLabels.Contains(trimmed) || Labels.Count >= MaxRemembered)
            return;
        if (WordPattern(trimmed, 2) is { } pattern)
            Labels.TryAdd(trimmed, pattern);
    }

    /// <summary>Remembers a volume or disk serial number the app has read, so it is replaced in reports.</summary>
    public static void RememberSerial(string? serial)
    {
        var trimmed = serial?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length < 4 || Serials.Count >= MaxRemembered)
            return;
        if (WordPattern(trimmed, 4) is { } pattern)
            Serials.TryAdd(trimmed, pattern);
        if (trimmed.Length == 8 && trimmed.All(char.IsAsciiHexDigit) && WordPattern(trimmed[..4] + "-" + trimmed[4..], 4) is { } dashed)
            Serials.TryAdd(trimmed[..4] + "-" + trimmed[4..], dashed);
    }

    /// <summary>Remembers a volume serial number read as a number.</summary>
    public static void RememberSerial(uint serial) => RememberSerial(serial.ToString("X8", CultureInfo.InvariantCulture));

    /// <summary>The text with every personal part replaced (null and empty stay as they are).</summary>
    [return: NotNullIfNotNull(nameof(text))]
    public string? Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        var result = RedactPathsAndUris(text);
        result = DeviceName().Replace(result, DeviceToken);
        result = EmailAddress().Replace(result, EmailToken);
        result = BearerToken().Replace(result, "Bearer <token>");
        result = Ipv6().Replace(result, IpToken);
        result = Ipv4().Replace(result, IpToken);
        result = SerialAfterKeyword().Replace(result, static m => m.Groups["lead"].Value + SerialToken);
        result = VolumeInDrive().Replace(result, static m => m.Groups["lead"].Value + LabelToken);
        result = LabelAfterKeyword().Replace(result, static m => m.Groups["lead"].Value + LabelToken);
        result = DashedSerial().Replace(result, SerialToken);
        result = HexSerial().Replace(result, SerialToken);

        foreach (var pattern in Serials.Values)
            result = pattern.Replace(result, SerialToken);
        foreach (var pattern in Labels.Values)
            result = pattern.Replace(result, LabelToken);

        // Names run before file-name patterns so dotted usernames such as j.md become <user>, not <file>.md.
        if (_user is not null)
            result = _user.Replace(result, UserToken);
        if (_machine is not null)
            result = _machine.Replace(result, MachineToken);
        if (_domain is not null)
            result = _domain.Replace(result, DomainToken);

        result = QuotedFileNamePattern.Replace(result, static m => m.Groups["q"].Value + FileToken + "." + m.Groups["ext"].Value + m.Groups["q"].Value);
        result = CurlyQuotedFileNamePattern.Replace(result, static m => m.Groups["q"].Value + FileToken + "." + m.Groups["ext"].Value + m.Groups["cq"].Value);
        result = BareFileNamePattern.Replace(result, static m => FileToken + "." + m.Groups["ext"].Value);

        return result;
    }

    /// <summary>
    /// For exception types, module and package names, and line numbers: redacts only paths and user/machine/domain names,
    /// leaving dotted identifiers (<c>System.Text.Json.JsonException</c>, <c>Newtonsoft.Json</c>) and version numbers intact.
    /// </summary>
    [return: NotNullIfNotNull(nameof(text))]
    public string? RedactIdentifier(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        var result = RedactPathsAndUris(text);
        if (_user is not null)
            result = _user.Replace(result, UserToken);
        if (_machine is not null)
            result = _machine.Replace(result, MachineToken);
        if (_domain is not null)
            result = _domain.Replace(result, DomainToken);
        return result;
    }

    private static string? ExtractProfileUserName(string? userProfile)
    {
        if (string.IsNullOrWhiteSpace(userProfile))
            return null;
        var trimmed = userProfile.Trim().TrimEnd('\\', '/');
        if (!trimmed.Contains('\\') && !trimmed.Contains('/'))
            return null;
        var leaf = Path.GetFileName(trimmed);
        return string.IsNullOrWhiteSpace(leaf) || leaf.Equals("Public", StringComparison.OrdinalIgnoreCase) ? null : leaf;
    }

    private static Regex? WordPattern(string? word, int minLength)
    {
        var trimmed = word?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length < minLength)
            return null;
        return new Regex(@"(?<![\p{L}\p{N}<%])" + Regex.Escape(trimmed) + @"(?![\p{L}\p{N}>%])", IgnoreCaseInvariant);
    }

    private static bool IsSeparator(char c) => c is '\\' or '/';

    private static bool IsNameStart(char c) =>
        char.IsLetterOrDigit(c) || c is '_' or '$' or '-' or '.' or '~' or '{' or '(' or '[' or '!' or '#' or '&' or '@' or '+' or '%' or '=' or ',' or ';';

    private static bool IsLooseNameChar(char c) =>
        char.IsLetterOrDigit(c) || c is '_' or '$' or '~' or '.' or '{' or '}' or '(' or ')' or '-';

    private static bool IsTerminator(string text, int p, bool inSingleQuotes)
    {
        char c = text[p];
        if (c is '"' or '<' or '>' or '|' or '\r' or '\n' or '\t' or '\0' or '*' or '?')
            return true;

        char next = p + 1 < text.Length ? text[p + 1] : ' ';
        if (c == '\'')
            return inSingleQuotes && !char.IsLetterOrDigit(next);
        if (c == ':')
            return !char.IsLetterOrDigit(next);
        return false;
    }

    private string RedactPathsAndUris(string text)
    {
        StringBuilder? builder = null;
        int copied = 0;
        int minLooseStart = 0;
        int i = 0;

        while (i < text.Length)
        {
            if (TrySkipPreservedSpan(text, i, out int skipEnd))
            {
                minLooseStart = Math.Max(minLooseStart, skipEnd);
                i = skipEnd;
                continue;
            }

            if (TryOneDriveFolder(text, i, out int odEnd, out bool odHasPath))
            {
                builder ??= new StringBuilder(text.Length);
                builder.Append(text, copied, i - copied).Append(odHasPath ? PathToken : "OneDrive");
                copied = odEnd;
                minLooseStart = odEnd;
                i = Math.Max(odEnd, i + 1);
                continue;
            }

            int root = RootLength(text, i, out bool isDrivePath);
            if (root > 0)
            {
                int end = PathEnd(text, i, root);
                if (isDrivePath && IsKeptRoot(text.AsSpan(i, end - i)))
                {
                    minLooseStart = Math.Max(minLooseStart, end);
                    i = Math.Max(end, i + 1);
                    continue;
                }

                builder ??= new StringBuilder(text.Length);
                builder.Append(text, copied, i - copied).Append(PathToken);
                copied = end;
                minLooseStart = end;
                i = Math.Max(end, i + 1);
                continue;
            }

            // Loose relative backslash path (for example Photos\2024\img.jpg) scanned linearly around the backslash.
            if (text[i] == '\\' && i > minLooseStart && i + 1 < text.Length
                && IsLooseNameChar(text[i - 1]) && IsLooseNameChar(text[i + 1]))
            {
                int left = i - 1;
                while (left > minLooseStart && IsLooseTokenChar(text[left - 1]))
                    left--;

                // Do not swallow an already-emitted token or opening delimiter.
                if (left == 0 || !IsLooseTokenBlockedBefore(text[left - 1]))
                {
                    int right = i + 2;
                    while (right < text.Length && !char.IsWhiteSpace(text[right]) && !IsTerminator(text, right, inSingleQuotes: false))
                        right++;

                    right = TrimTrailingPunctuation(text, left, right);
                    if (right > i + 1)
                    {
                        builder ??= new StringBuilder(text.Length);
                        builder.Append(text, copied, left - copied).Append(PathToken);
                        copied = right;
                        minLooseStart = right;
                        i = right;
                        continue;
                    }
                }
            }

            i++;
        }

        if (builder is null)
            return text;

        builder.Append(text, copied, text.Length - copied);
        return builder.ToString();
    }

    private static bool IsLooseTokenChar(char c) =>
        !char.IsWhiteSpace(c) && c is not ('"' or '\'' or '<' or '>' or '|' or '*' or '?' or ':');

    private static bool IsLooseTokenBlockedBefore(char c) => c is '<' or '>' or '%';

    private static bool TrySkipPreservedSpan(string text, int i, out int skipEnd)
    {
        skipEnd = 0;

        // Skip existing placeholders (<path>, <user>, ...) and %USERPROFILE% so re-running stays idempotent.
        if (text[i] == '<')
        {
            int limit = Math.Min(text.Length, i + 24);
            for (int k = i + 1; k < limit; k++)
            {
                char c = text[k];
                if (c == '>')
                {
                    skipEnd = k + 1;
                    return true;
                }
                if (char.IsWhiteSpace(c) || IsSeparator(c))
                    break;
            }
        }
        else if (text.AsSpan(i).StartsWith(ProfileToken, StringComparison.Ordinal))
        {
            skipEnd = i + ProfileToken.Length;
            return true;
        }

        // Preserve non-file web URLs (https://..., http://..., ftp://..., etc.).
        if (TryWebUrlEnd(text, i, out int urlEnd))
        {
            skipEnd = urlEnd;
            return true;
        }

        // Preserve deterministic source-map prefixes (/_/..., /_p/...).
        char previous = i > 0 ? text[i - 1] : ' ';
        if (text[i] == '/'
            && (i == 0 || char.IsWhiteSpace(previous) || previous is '"' or '\'' or '(' or '[' or '{' or '=' or ',' or ';' or '|' or '*')
            && (text.AsSpan(i).StartsWith("/_/", StringComparison.Ordinal) || text.AsSpan(i).StartsWith("/_p/", StringComparison.Ordinal)))
        {
            int p = i + 3;
            while (p < text.Length && !char.IsWhiteSpace(text[p]) && !IsTerminator(text, p, inSingleQuotes: false))
                p++;
            skipEnd = p;
            return true;
        }

        return false;
    }

    private static bool TryWebUrlEnd(string text, int i, out int urlEnd)
    {
        urlEnd = 0;
        if (!char.IsAsciiLetter(text[i]))
            return false;
        if (i > 0 && (char.IsLetterOrDigit(text[i - 1]) || text[i - 1] is '_' or '+' or '-' or '.' or ':' or '/' or '\\'))
            return false;

        int p = i + 1;
        int limit = Math.Min(text.Length, i + 24);
        while (p < limit && (char.IsAsciiLetterOrDigit(text[p]) || text[p] is '+' or '-' or '.'))
            p++;

        int schemeLength = p - i;
        if (schemeLength < 2 || p + 2 >= text.Length || text[p] != ':' || text[p + 1] != '/' || text[p + 2] != '/')
            return false;

        if (text.AsSpan(i, schemeLength).Equals("file", StringComparison.OrdinalIgnoreCase))
            return false;

        int q = p + 3;
        while (q < text.Length && !char.IsWhiteSpace(text[q]) && text[q] is not ('"' or '\'' or '<' or '>' or '|' or ')' or ']' or '\r' or '\n' or '\t' or '\0'))
            q++;

        urlEnd = q;
        return true;
    }

    private static bool TryOneDriveFolder(string text, int i, out int end, out bool hasPath)
    {
        end = 0;
        hasPath = false;

        if (!text.AsSpan(i).StartsWith("OneDrive - ", StringComparison.OrdinalIgnoreCase))
            return false;

        char previous = i > 0 ? text[i - 1] : ' ';
        if (i > 0 && (char.IsLetterOrDigit(previous) || previous is '_' or '-' or '\\' or '/'))
            return false;

        int orgStart = i + "OneDrive - ".Length;
        if (orgStart >= text.Length || !char.IsLetter(text[orgStart]))
            return false;

        bool inSingleQuotes = i > 0 && text[i - 1] == '\'';
        int p = orgStart;
        bool sawSeparator = false;
        while (p < text.Length && !IsTerminator(text, p, inSingleQuotes))
        {
            if (IsSeparator(text[p]))
            {
                sawSeparator = true;
                break;
            }
            if (text[p] is '\r' or '\n')
                break;
            p++;
        }

        if (sawSeparator)
        {
            hasPath = true;
            end = PathEnd(text, i, p - i);
            return true;
        }

        // Standalone "OneDrive - <Org>" without slashes: require an uppercase initial so English prose like "OneDrive - failed" stays intact.
        if (!char.IsUpper(text[orgStart]))
            return false;

        int q = orgStart;
        while (q < text.Length)
        {
            while (q < text.Length && !char.IsWhiteSpace(text[q]) && text[q] is not ('"' or '\'' or '<' or '>' or '|' or ',' or ';' or ')' or ']' or '\r' or '\n' or '\t' or '\0'))
                q++;

            int nextWord = q;
            while (nextWord < text.Length && text[nextWord] is ' ' or '\t')
                nextWord++;

            if (nextWord < text.Length && (char.IsUpper(text[nextWord]) || text[nextWord] == '&'))
            {
                q = nextWord + 1;
                continue;
            }
            break;
        }

        while (q > orgStart && text[q - 1] is '.' or ',' or ';')
            q--;

        if (q <= orgStart)
            return false;

        end = q;
        return true;
    }

    /// <summary>The length of the path root starting at <paramref name="i"/>, or 0 when no path starts there.</summary>
    private static int RootLength(string text, int i, out bool isDrivePath)
    {
        isDrivePath = false;
        char c = text[i];
        char previous = i > 0 ? text[i - 1] : ' ';

        // file://... and file:///X:/...
        if ((c is 'f' or 'F')
            && text.AsSpan(i).StartsWith("file://", StringComparison.OrdinalIgnoreCase)
            && !char.IsLetterOrDigit(previous) && previous is not '_')
        {
            int p = i + 7;
            while (p < text.Length && text[p] == '/')
                p++;
            if (p + 2 < text.Length && char.IsAsciiLetter(text[p]) && text[p + 1] == ':' && IsSeparator(text[p + 2]))
                return p + 3 - i;
            return p < text.Length && (IsNameStart(text[p]) || text[p] == '%') ? p - i : 0;
        }

        // X:\ or X:/ or X:// (drive letter directly behind a word like "openedC:\..." still counts, except real 2+ letter schemes "://").
        if (char.IsAsciiLetter(c) && i + 2 < text.Length && text[i + 1] == ':' && IsSeparator(text[i + 2])
            && previous is not '%' and not '_'
            && !(text[i + 2] == '/' && i + 3 < text.Length && text[i + 3] == '/' && char.IsLetterOrDigit(previous)))
        {
            isDrivePath = true;
            return text[i + 2] == '/' && i + 3 < text.Length && text[i + 3] == '/' ? 4 : 3;
        }

        bool fresh = i == 0 || char.IsWhiteSpace(previous) || previous is '"' or '\'' or '(' or '[' or '{' or '=' or ',' or ';' or '|' or '*' or ':';
        if (!fresh)
            return 0;

        if (c == '/')
        {
            if (previous == ':')
                return 0;

            // //server/share...
            if (i + 2 < text.Length && text[i + 1] == '/' && IsNameStart(text[i + 2]) && text[i + 2] != '_')
                return HasSeparatorInToken(text, i + 2, '/') ? 2 : 0;

            // /Users/<name> or /home/<name>
            if (text.AsSpan(i).StartsWith("/Users/", StringComparison.OrdinalIgnoreCase) && i + 7 < text.Length && (IsNameStart(text[i + 7]) || text[i + 7] == '%'))
                return 7;
            if (text.AsSpan(i).StartsWith("/home/", StringComparison.OrdinalIgnoreCase) && i + 6 < text.Length && (IsNameStart(text[i + 6]) || text[i + 6] == '%'))
                return 6;

            return 0;
        }

        if (c != '\\')
            return 0;

        int run = 0;
        while (i + run < text.Length && text[i + run] == '\\')
            run++;
        int after = i + run;
        if (after >= text.Length)
            return 0;

        if (run >= 2)
        {
            // \\?\ and \\.\ (including doubled backslashes in escaped text), with the drive that may follow.
            if (text[after] is '?' or '.' && after + 1 < text.Length && text[after + 1] == '\\')
                return DevicePrefixEnd(text, after + 1) - i;
            // \\server\share and \\\\server\\share
            return IsNameStart(text[after]) && text[after] != '.' ? run : 0;
        }

        // \??\C:\...
        if (text.AsSpan(after).StartsWith(@"??\", StringComparison.Ordinal))
            return DevicePrefixEnd(text, after + 2) - i;

        // \Users\<name> or \home\<name> (including truncated names)
        if (text.AsSpan(i).StartsWith(@"\Users\", StringComparison.OrdinalIgnoreCase) && i + 7 < text.Length && IsNameStart(text[i + 7]))
            return 7;
        if (text.AsSpan(i).StartsWith(@"\home\", StringComparison.OrdinalIgnoreCase) && i + 6 < text.Length && IsNameStart(text[i + 6]))
            return 6;

        // \Device\HarddiskVolume3\..., \folder\file.jpg
        return IsNameStart(text[after]) && HasSecondSeparator(text, after) ? 1 : 0;
    }

    private static bool HasSeparatorInToken(string text, int p, char sep)
    {
        for (; p < text.Length && !char.IsWhiteSpace(text[p]) && !IsTerminator(text, p, inSingleQuotes: false); p++)
        {
            if (text[p] == sep && p + 1 < text.Length && IsNameStart(text[p + 1]))
                return true;
        }
        return false;
    }

    private static int DevicePrefixEnd(string text, int p)
    {
        while (p < text.Length && text[p] == '\\')
            p++;
        if (p + 1 < text.Length && char.IsAsciiLetter(text[p]) && text[p + 1] == ':')
            p += 2;
        return p;
    }

    private static bool HasSecondSeparator(string text, int p)
    {
        for (; p < text.Length && !char.IsWhiteSpace(text[p]) && !IsTerminator(text, p, inSingleQuotes: false); p++)
        {
            if (IsSeparator(text[p]) && p + 1 < text.Length && IsNameStart(text[p + 1]))
                return true;
        }
        return false;
    }

    private static int PathEnd(string text, int start, int root)
    {
        bool inSingleQuotes = start > 0 && text[start - 1] == '\'';
        int p = start + root;
        while (p < text.Length && !IsTerminator(text, p, inSingleQuotes) && !TryWebUrlEnd(text, p, out _) && RootLength(text, p, out _) == 0)
            p++;

        int lastSeparator = -1;
        for (int k = p - 1; k >= start; k--)
        {
            if (IsSeparator(text[k]))
            {
                lastSeparator = k;
                break;
            }
        }

        int tailStart = Math.Max(lastSeparator + 1, start + root);
        string tail = text[tailStart..p];

        int cut = tail.Length;
        bool device = text.AsSpan(start, root).Contains(@".\", StringComparison.Ordinal);
        if (tail.Length > 0 && char.IsWhiteSpace(tail[0]))
            cut = 0;
        else if (device && tail.IndexOfAny([' ', '\t']) is >= 0 and var space)
            cut = space;
        else if (tail.Any(static c => char.IsWhiteSpace(c) || c == '\''))
        {
            Match? last = null;
            foreach (Match m in ExtensionInText().Matches(tail))
                last = m;
            if (last is not null)
                cut = last.Index + last.Length;
        }

        cut = TrimTrailingTailPunctuation(tail, cut);
        return Math.Max(tailStart + cut, start + root);
    }

    private static int TrimTrailingTailPunctuation(string tail, int cut)
    {
        while (cut > 0)
        {
            char c = tail[cut - 1];
            if (char.IsWhiteSpace(c) || c is '.' or ',' or ';')
            {
                cut--;
                continue;
            }
            if (c == ')' && CountChars(tail.AsSpan(0, cut), ')') > CountChars(tail.AsSpan(0, cut), '('))
            {
                cut--;
                continue;
            }
            if (c == ']' && CountChars(tail.AsSpan(0, cut), ']') > CountChars(tail.AsSpan(0, cut), '['))
            {
                cut--;
                continue;
            }
            break;
        }
        return cut;
    }

    private static int TrimTrailingPunctuation(string text, int start, int end)
    {
        while (end > start)
        {
            char c = text[end - 1];
            if (c is '.' or ',' or ';')
            {
                end--;
                continue;
            }
            if (c == ')' && CountChars(text.AsSpan(start, end - start), ')') > CountChars(text.AsSpan(start, end - start), '('))
            {
                end--;
                continue;
            }
            if (c == ']' && CountChars(text.AsSpan(start, end - start), ']') > CountChars(text.AsSpan(start, end - start), '['))
            {
                end--;
                continue;
            }
            break;
        }
        return end;
    }

    private static int CountChars(ReadOnlySpan<char> span, char ch)
    {
        int count = 0;
        foreach (char c in span)
        {
            if (c == ch)
                count++;
        }
        return count;
    }

    private bool IsKeptRoot(ReadOnlySpan<char> path)
    {
        foreach (var root in _keptRoots)
        {
            if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                && (path.Length == root.Length || IsSeparator(path[root.Length])))
            {
                return true;
            }
        }

        if (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && IsSeparator(path[2]))
        {
            var rest = path[3..];
            foreach (var folder in BuiltInKeptFolderNames)
            {
                if (rest.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
                    && (rest.Length == folder.Length || IsSeparator(rest[folder.Length])))
                {
                    return true;
                }
            }
        }

        return false;
    }

    [GeneratedRegex(@"\.[A-Za-z0-9]{1,8}(?=$|[\s,;)\]']|\.(?:\s|$))", RegexOptions.CultureInvariant)]
    private static partial Regex ExtensionInText();

    [GeneratedRegex(@"\b(?:PhysicalDrive\d+|HarddiskVolume(?:ShadowCopy)?\d+|Harddisk\d+(?:Partition\d+)?|CdRom\d+|Volume\{[0-9a-f\-]{36}\})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeviceName();

    [GeneratedRegex(@"(?<lead>\bserial(?:\s*(?:number|no\.?|#)\s*(?:is\b|[:=])?|\s*(?:is\b|[:=]))\s*)[^\s,;)'""]{2,}",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SerialAfterKeyword();

    [GeneratedRegex(@"(?<lead>\bvolume\s+in\s+drive\s+[a-z]:?\s+is\s+)[^\r\n]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VolumeInDrive();

    [GeneratedRegex(@"(?<lead>\b(?:volume\s+)?label\s*(?:is\b|[:=])\s*)(?:""[^""]*""|'[^']*'|[^\r\n,;)]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LabelAfterKeyword();

    [GeneratedRegex(@"(?<![\w\-])[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}(?![\w\-])", RegexOptions.CultureInvariant)]
    private static partial Regex DashedSerial();

    [GeneratedRegex(@"(?<![\w\-])(?=[0-9A-Fa-f]{0,7}[0-9])(?=[0-9A-Fa-f]{0,7}[A-Fa-f])[0-9A-Fa-f]{8}(?![\w\-])", RegexOptions.CultureInvariant)]
    private static partial Regex HexSerial();

    [GeneratedRegex(@"(?<![\w<])[\w.+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}(?![\w.>])",
        RegexOptions.CultureInvariant)]
    private static partial Regex EmailAddress();

    [GeneratedRegex(@"\bBearer\s+[A-Za-z0-9\-._~+/]+=*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerToken();

    [GeneratedRegex(@"(?<![\w.=])(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)(?![\w.]*\w)",
        RegexOptions.CultureInvariant)]
    private static partial Regex Ipv4();

    [GeneratedRegex(@"(?<![\w:])(?:(?:[0-9a-f]{1,4}:){7}[0-9a-f]{1,4}|(?:[0-9a-f]{1,4}:){1,6}(?::[0-9a-f]{1,4}){1,6}|(?:[0-9a-f]{1,4}:){1,7}:|:(?::[0-9a-f]{1,4}){1,7})(?![\w:])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Ipv6();
}
