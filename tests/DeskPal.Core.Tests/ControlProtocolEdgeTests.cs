using System.Text.Json;
using System.Text.Json.Nodes;
using DeskPal.Core.Integration;

namespace DeskPal.Core.Tests;

public sealed class ControlProtocolEdgeTests
{
    [Fact]
    public void ControlCommands_all_has_eight_unique_commands_with_expected_readonly_classification()
    {
        Assert.Equal(8, ControlCommands.All.Count);
        Assert.Equal(8, ControlCommands.All.Distinct(StringComparer.Ordinal).Count());

        var expectedReadOnly = new[] { ControlCommands.Ping, ControlCommands.Status, ControlCommands.Open };
        var expectedMutating = new[]
        {
            ControlCommands.BreakStart,
            ControlCommands.FocusOn,
            ControlCommands.FocusOff,
            ControlCommands.Pause,
            ControlCommands.Resume,
        };

        foreach (var cmd in expectedReadOnly)
        {
            Assert.True(ControlCommands.IsReadOnly(cmd));
            Assert.True(new ControlCommand(cmd).IsReadOnly);
        }

        foreach (var cmd in expectedMutating)
        {
            Assert.False(ControlCommands.IsReadOnly(cmd));
            Assert.False(new ControlCommand(cmd).IsReadOnly);
        }

        Assert.False(ControlCommands.IsReadOnly("unknown"));
        Assert.False(ControlCommands.IsReadOnly("PING"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t\r\n  ")]
    public void Parse_rejects_null_or_whitespace_as_bad_request(string? input)
    {
        var parsed = ControlParser.Parse(input);
        Assert.Null(parsed.Command);
        Assert.Equal(ControlErrors.BadRequest, parsed.Error);
        Assert.False(string.IsNullOrEmpty(parsed.Message));
    }

    [Theory]
    [InlineData("\"ping\"")]
    [InlineData("42")]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("[]")]
    public void Parse_rejects_non_object_json_roots(string json)
    {
        var parsed = ControlParser.Parse(json);
        Assert.Null(parsed.Command);
        Assert.Equal(ControlErrors.BadRequest, parsed.Error);
    }

    [Fact]
    public void Parse_rejects_json_exceeding_max_depth_without_throwing()
    {
        var open = string.Concat(Enumerable.Repeat("{\"a\":", 20));
        var close = new string('}', 20);
        var deep = open + "1" + close;

        var parsed = ControlParser.Parse(deep);
        Assert.Null(parsed.Command);
        Assert.Equal(ControlErrors.BadRequest, parsed.Error);
    }

    [Theory]
    [InlineData("""{"v":0,"cmd":"ping"}""")]
    [InlineData("""{"v":-1,"cmd":"ping"}""")]
    [InlineData("""{"v":1.5,"cmd":"ping"}""")]
    [InlineData("""{"v":null,"cmd":"ping"}""")]
    [InlineData("""{"v":true,"cmd":"ping"}""")]
    [InlineData("""{"v":{},"cmd":"ping"}""")]
    public void Parse_rejects_unsupported_or_non_integer_versions(string json)
    {
        var parsed = ControlParser.Parse(json);
        Assert.Null(parsed.Command);
        Assert.Equal(ControlErrors.UnsupportedVersion, parsed.Error);
    }

    [Theory]
    [InlineData("""{"v":1,"cmd":123}""")]
    [InlineData("""{"v":1,"cmd":null}""")]
    [InlineData("""{"v":1,"cmd":true}""")]
    [InlineData("""{"v":1,"cmd":{}}""")]
    [InlineData("""{"v":1,"cmd":[]}""")]
    public void Parse_rejects_non_string_cmd(string json)
    {
        var parsed = ControlParser.Parse(json);
        Assert.Null(parsed.Command);
        Assert.Equal(ControlErrors.BadRequest, parsed.Error);
    }

    [Theory]
    [InlineData("""{"v":1,"cmd":"ping","args":123}""")]
    [InlineData("""{"v":1,"cmd":"ping","args":"fast"}""")]
    [InlineData("""{"v":1,"cmd":"ping","args":true}""")]
    public void Parse_rejects_non_object_args(string json)
    {
        var parsed = ControlParser.Parse(json);
        Assert.Null(parsed.Command);
        Assert.Equal(ControlErrors.BadArgs, parsed.Error);
    }

    [Theory]
    [InlineData("""{"v":1,"cmd":"  PiNg  "}""", ControlCommands.Ping)]
    [InlineData("""{"v":1,"cmd":"\tReSuMe\n"}""", ControlCommands.Resume)]
    [InlineData("""{"v":1,"cmd":" Focus.Off "}""", ControlCommands.FocusOff)]
    public void Parse_trims_and_lowercases_command_name(string json, string expected)
    {
        var parsed = ControlParser.Parse(json);
        Assert.Null(parsed.Error);
        Assert.Equal(expected, parsed.Command?.Name);
    }

    [Fact]
    public void Parse_open_defaults_to_home_without_args()
    {
        var parsed = ControlParser.Parse("""{"v":1,"cmd":"open"}""");
        Assert.Null(parsed.Error);
        Assert.Equal(ControlCommands.Open, parsed.Command!.Name);
        Assert.Equal("home", parsed.Command.Page);
        Assert.Null(parsed.Command.Section);
        Assert.True(parsed.Command.IsReadOnly);
    }

    [Theory]
    [InlineData("settings", "automation", "settings", "automation")]
    [InlineData("  SETTINGS  ", "  AuToMaTiOn ", "settings", "automation")]
    [InlineData("settings", "other", "settings", null)]
    [InlineData("garden", "automation", "garden", null)]
    [InlineData("bloop", null, "bloop", null)]
    [InlineData("today", null, "today", null)]
    [InlineData("about", null, "about", null)]
    [InlineData("nonexistent", "automation", "home", null)]
    public void Parse_open_normalizes_page_and_section(string page, string? section, string expectedPage, string? expectedSection)
    {
        var sectionPart = section is null ? "" : $",\"section\":\"{section}\"";
        var json = $"{{\"v\":1,\"cmd\":\"open\",\"args\":{{\"page\":\"{page}\"{sectionPart}}}}}";
        var parsed = ControlParser.Parse(json);

        Assert.Null(parsed.Error);
        Assert.Equal(expectedPage, parsed.Command!.Page);
        Assert.Equal(expectedSection, parsed.Command.Section);
    }

    [Fact]
    public void Parse_open_ignores_non_string_page_and_section_and_falls_back_to_home()
    {
        var parsed = ControlParser.Parse("""{"v":1,"cmd":"open","args":{"page":42,"section":true}}""");
        Assert.Null(parsed.Error);
        Assert.Equal("home", parsed.Command!.Page);
        Assert.Null(parsed.Command.Section);
    }

    [Theory]
    [InlineData("stretch", NudgeKind.Stretch)]
    [InlineData("  WATER ", NudgeKind.Water)]
    [InlineData("Eyes", NudgeKind.Eyes)]
    [InlineData("\tWalk\t", NudgeKind.Walk)]
    public void Parse_break_start_accepts_all_four_kinds(string rawKind, NudgeKind expected)
    {
        var json = JsonSerializer.Serialize(new { v = 1, cmd = "break.start", args = new { kind = rawKind } });
        var parsed = ControlParser.Parse(json);

        Assert.Null(parsed.Error);
        Assert.Equal(ControlCommands.BreakStart, parsed.Command!.Name);
        Assert.Equal(expected, parsed.Command.Kind);
    }

    [Theory]
    [InlineData("""{"v":1,"cmd":"break.start","args":{}}""")]
    [InlineData("""{"v":1,"cmd":"break.start","args":{"kind":123}}""")]
    [InlineData("""{"v":1,"cmd":"break.start","args":{"kind":null}}""")]
    [InlineData("""{"v":1,"cmd":"break.start","args":{"kind":"   "}}""")]
    public void Parse_break_start_rejects_missing_or_invalid_kind(string json)
    {
        var parsed = ControlParser.Parse(json);
        Assert.Null(parsed.Command);
        Assert.Equal(ControlErrors.BadArgs, parsed.Error);
    }

    [Theory]
    [InlineData("""{"v":1,"cmd":"focus.on","args":{"minutes":null}}""", 25)]
    [InlineData("""{"v":1,"cmd":"pause","args":{"minutes":null}}""", 30)]
    [InlineData("""{"v":1,"cmd":"focus.on","args":{"minutes":5}}""", 5)]
    [InlineData("""{"v":1,"cmd":"focus.on","args":{"minutes":120}}""", 120)]
    [InlineData("""{"v":1,"cmd":"pause","args":{"minutes":5}}""", 5)]
    [InlineData("""{"v":1,"cmd":"pause","args":{"minutes":480}}""", 480)]
    [InlineData("""{"v":1,"cmd":"focus.on","args":{"minutes":24.5}}""", 24)]
    [InlineData("""{"v":1,"cmd":"focus.on","args":{"minutes":25.5}}""", 26)]
    public void Parse_minutes_handles_null_boundaries_and_rounding(string json, int expectedMinutes)
    {
        var parsed = ControlParser.Parse(json);
        Assert.Null(parsed.Error);
        Assert.Equal(expectedMinutes, parsed.Command!.Minutes);
    }

    [Theory]
    [InlineData("""{"v":1,"cmd":"focus.on","args":{"minutes":true}}""")]
    [InlineData("""{"v":1,"cmd":"focus.on","args":{"minutes":{}}}""")]
    [InlineData("""{"v":1,"cmd":"focus.on","args":{"minutes":[]}}""")]
    [InlineData("""{"v":1,"cmd":"pause","args":{"minutes":1e309}}""")]
    [InlineData("""{"v":1,"cmd":"focus.on","args":{"minutes":-1e309}}""")]
    public void Parse_minutes_rejects_non_numbers_and_overflow_infinities(string json)
    {
        var parsed = ControlParser.Parse(json);
        Assert.Null(parsed.Command);
        Assert.Equal(ControlErrors.BadArgs, parsed.Error);
    }

    [Fact]
    public void ControlReply_fail_omits_optional_null_fields_and_keeps_message_when_set()
    {
        var minimal = ControlReply.Fail(ControlErrors.Busy).ToJson();
        using (var doc = JsonDocument.Parse(minimal))
        {
            Assert.False(doc.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal(ControlErrors.Busy, doc.RootElement.GetProperty("error").GetString());
            Assert.False(doc.RootElement.TryGetProperty("message", out _));
            Assert.False(doc.RootElement.TryGetProperty("result", out _));
            Assert.False(doc.RootElement.TryGetProperty("status", out _));
        }

        var detailed = ControlReply.Fail(ControlErrors.Denied, "User denied.").ToJson();
        using (var doc = JsonDocument.Parse(detailed))
        {
            Assert.Equal("User denied.", doc.RootElement.GetProperty("message").GetString());
        }
    }

    [Fact]
    public void ControlReply_done_deep_clones_nodes_and_serializes_single_line()
    {
        var result = new JsonObject { ["app"] = "DeskPal" };
        var status = new JsonObject { ["state"] = "active" };
        var reply = ControlReply.Done(result, status);

        var first = reply.ToJson();
        var second = reply.ToJson();

        Assert.Equal(first, second);
        Assert.DoesNotContain('\n', first);
        Assert.DoesNotContain('\r', first);

        using var doc = JsonDocument.Parse(first);
        Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal("DeskPal", doc.RootElement.GetProperty("result").GetProperty("app").GetString());
        Assert.Equal("active", doc.RootElement.GetProperty("status").GetProperty("state").GetString());
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("", "", null)]
    [InlineData(@"C:\Tools\app.exe", "", @"C:\Tools\app.exe")]
    [InlineData("", "Contoso.Tool_abc123", "pkg:Contoso.Tool_abc123")]
    [InlineData(@"C:\Tools\app.exe", "Contoso.Tool_abc123", "pkg:Contoso.Tool_abc123")]
    public void CallerInfo_appid_prefers_non_empty_package_family_over_exe_path(string? exe, string? pkg, string? expected)
    {
        var info = new CallerInfo(10, exe, pkg);
        Assert.Equal(expected, info.AppId);
    }

    [Theory]
    [InlineData("pkg:34458MindtheApp.AutomationPortal_24e29cj9741rt", "Automation Portal")]
    [InlineData("PKG:34458MINDTHEAPP.AUTOMATIONPORTAL_24E29CJ9741RT", "Automation Portal")]
    [InlineData("pkg:12345Contoso.MyHelper_98765abc", "MyHelper")]
    [InlineData("pkg:StandaloneApp_98765abc", "StandaloneApp")]
    [InlineData("pkg:TrailingDot._98765abc", "TrailingDot.")]
    [InlineData(@"C:\Program Files\My App\runner tool.exe", "runner tool")]
    [InlineData(@"C:\Tools\noext", "noext")]
    public void CallerInfo_display_name_formats_store_packages_and_exe_paths(string appId, string expected)
    {
        Assert.Equal(expected, CallerInfo.DisplayNameFor(appId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void CallerInfo_display_name_returns_unknown_app_label_for_missing_appid(string? appId)
    {
        var label = CallerInfo.DisplayNameFor(appId);
        Assert.Equal(Str.Get("App_UnknownApp"), label);
        Assert.False(string.IsNullOrWhiteSpace(label));
    }
}
