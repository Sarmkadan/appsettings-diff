using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace AppsettingsDiff;

/// <summary>
/// End-to-end tests for <see cref="Program.Main"/>: argument parsing, file and directory loading,
/// output routing between stdout and stderr, and exit codes. Console writers are process-global,
/// so these tests share <see cref="ProgramConsoleCollection"/> and never run in parallel.
/// </summary>
[Collection(ProgramConsoleCollection.Name)]
public class ProgramCliTests : IDisposable
{
    private const int ExitSuccess = 0;
    private const int ExitDifferencesFound = 1;
    private const int ExitError = 2;

    private readonly string _tempDir;
    private readonly TextWriter _originalOut;
    private readonly TextWriter _originalErr;

    public ProgramCliTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "appsettings-diff-cli-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _originalOut = Console.Out;
        _originalErr = Console.Error;
    }

    public void Dispose()
    {
        Console.SetOut(_originalOut);
        Console.SetError(_originalErr);
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    [Fact]
    public void Main_IdenticalFiles_ReturnsSuccess()
    {
        var baseFile = WriteFile("base.json", """{ "Name": "a", "Port": 80 }""");
        var targetFile = WriteFile("target.json", """{ "Name": "a", "Port": 80 }""");

        var (exitCode, stdout, stderr) = Run("diff", baseFile, targetFile, "--format", "json", "--fail-on", "any");

        Assert.Equal(ExitSuccess, exitCode);
        Assert.Equal(0, CountEntries(stdout));
        Assert.Equal(string.Empty, stderr);
    }

    [Fact]
    public void Main_DifferingFilesWithoutFailOn_ReturnsSuccess()
    {
        var baseFile = WriteFile("base.json", """{ "Name": "a" }""");
        var targetFile = WriteFile("target.json", """{ "Name": "b" }""");

        var (exitCode, _, _) = Run("diff", baseFile, targetFile, "--format", "json");

        Assert.Equal(ExitSuccess, exitCode);
    }

    [Fact]
    public void Main_DifferingFilesWithFailOnAny_ReturnsDifferencesFound()
    {
        var baseFile = WriteFile("base.json", """{ "Name": "a" }""");
        var targetFile = WriteFile("target.json", """{ "Name": "b" }""");

        var (exitCode, _, _) = Run("diff", baseFile, targetFile, "--format", "json", "--fail-on", "any");

        Assert.Equal(ExitDifferencesFound, exitCode);
    }

    [Fact]
    public void Main_FailOnMissingWithKeyRemoved_ReturnsDifferencesFound()
    {
        var baseFile = WriteFile("base.json", """{ "Name": "a", "Legacy": "x" }""");
        var targetFile = WriteFile("target.json", """{ "Name": "a" }""");

        var (exitCode, stdout, _) = Run("diff", baseFile, targetFile, "--format", "json", "--fail-on", "missing");

        Assert.Equal(ExitDifferencesFound, exitCode);
        Assert.Contains("\"Removed\"", stdout);
    }

    [Fact]
    public void Main_FailOnMissingWithOnlyAddedAndChanged_ReturnsSuccess()
    {
        var baseFile = WriteFile("base.json", """{ "Name": "a" }""");
        var targetFile = WriteFile("target.json", """{ "Name": "b", "Extra": "x" }""");

        var (exitCode, stdout, _) = Run("diff", baseFile, targetFile, "--format", "json", "--fail-on", "missing");

        Assert.Equal(ExitSuccess, exitCode);
        Assert.Contains("\"Added\"", stdout);
        Assert.Contains("\"Changed\"", stdout);
    }

    [Fact]
    public void Main_IgnoreWildcard_RemovesMatchingEntriesFromJson()
    {
        var baseFile = WriteFile("base.json", """{ "Logging": { "LogLevel": "Info" }, "Name": "a" }""");
        var targetFile = WriteFile("target.json", """{ "Logging": { "LogLevel": "Debug" }, "Name": "b" }""");

        var (exitCode, stdout, _) = Run("diff", baseFile, targetFile, "--format", "json", "--ignore", "Logging:*");

        Assert.Equal(ExitSuccess, exitCode);
        Assert.DoesNotContain("Logging:LogLevel", stdout);
        Assert.Contains("\"Name\"", stdout);
    }

    [Fact]
    public void Main_IgnorePlainSubstring_RemovesMatchingEntriesFromJson()
    {
        var baseFile = WriteFile("base.json", """{ "Logging": { "LogLevel": "Info" }, "Name": "a" }""");
        var targetFile = WriteFile("target.json", """{ "Logging": { "LogLevel": "Debug" }, "Name": "b" }""");

        var (exitCode, stdout, _) = Run("diff", baseFile, targetFile, "--format", "json", "--ignore", "LogLevel");

        Assert.Equal(ExitSuccess, exitCode);
        Assert.DoesNotContain("LogLevel", stdout);
        Assert.Contains("\"Name\"", stdout);
    }

    [Fact]
    public void Main_PathOption_RestrictsEntriesToPrefix()
    {
        var baseFile = WriteFile("base.json", """{ "Logging": { "LogLevel": "Info" }, "Name": "a" }""");
        var targetFile = WriteFile("target.json", """{ "Logging": { "LogLevel": "Debug" }, "Name": "b" }""");

        var (exitCode, stdout, _) = Run("diff", baseFile, targetFile, "--format", "json", "--path", "Logging");

        Assert.Equal(ExitSuccess, exitCode);
        Assert.Contains("Logging:LogLevel", stdout);
        Assert.DoesNotContain("\"Key\": \"Name\"", stdout);
    }

    [Fact]
    public void Main_DefaultOutput_RedactsSensitiveValue()
    {
        var baseFile = WriteFile("base.json", """{ "Db": { "Password": "old-secret-value" } }""");
        var targetFile = WriteFile("target.json", """{ "Db": { "Password": "new-secret-value" } }""");

        var (_, stdout, _) = Run("diff", baseFile, targetFile, "--format", "json");

        Assert.Contains("[REDACTED]", stdout);
        Assert.DoesNotContain("new-secret-value", stdout);
        Assert.DoesNotContain("old-secret-value", stdout);
    }

    [Fact]
    public void Main_ShowSecrets_ExposesSensitiveValue()
    {
        var baseFile = WriteFile("base.json", """{ "Db": { "Password": "old-secret-value" } }""");
        var targetFile = WriteFile("target.json", """{ "Db": { "Password": "new-secret-value" } }""");

        var (exitCode, stdout, _) = Run("diff", baseFile, targetFile, "--format", "json", "--show-secrets");

        Assert.Equal(ExitSuccess, exitCode);
        Assert.Contains("new-secret-value", stdout);
        Assert.DoesNotContain("[REDACTED]", stdout);
    }

    [Fact]
    public void Main_MaskSensitive_PrintsStars()
    {
        var baseFile = WriteFile("base.json", """{ "Db": { "Password": "old-secret-value" } }""");
        var targetFile = WriteFile("target.json", """{ "Db": { "Password": "new-secret-value" } }""");

        var (exitCode, stdout, _) = Run("diff", baseFile, targetFile, "--format", "json", "--mask-sensitive");

        Assert.Equal(ExitSuccess, exitCode);
        Assert.Contains("***", stdout);
        Assert.DoesNotContain("new-secret-value", stdout);
        Assert.DoesNotContain("[REDACTED]", stdout);
    }

    [Fact]
    public void Main_StatsWithJsonFormat_KeepsStdoutParseableAndWritesSummarToStderr()
    {
        var baseFile = WriteFile("base.json", """{ "Kept": "same", "Removed": "x", "Changed": "a", "Retries": "3" }""");
        var targetFile = WriteFile("target.json", """{ "Kept": "same", "Changed": "b", "Retries": "three", "Added": "y" }""");

        var (exitCode, stdout, stderr) = Run("diff", baseFile, targetFile, "--format", "json", "--stats");

        Assert.Equal(ExitSuccess, exitCode);
        using var document = JsonDocument.Parse(stdout);
        Assert.Equal(JsonValueKind.Object, document.RootElement.ValueKind);
        Assert.Contains("1 added, 1 removed, 2 changed, 1 unchanged", stderr);
    }

    [Fact]
    public void Main_VerboseFlag_WritesStepLinesOnlyToStderr()
    {
        var baseFile = WriteFile("base.json", """{ "Name": "a" }""");
        var targetFile = WriteFile("target.json", """{ "Name": "b" }""");

        var (exitCode, stdout, stderr) = Run("diff", baseFile, targetFile, "--format", "json", "--verbose");

        Assert.Equal(ExitSuccess, exitCode);
        Assert.Contains("[appsettings-diff] step=resolved", stderr);
        Assert.DoesNotContain("[appsettings-diff]", stdout);
        using var document = JsonDocument.Parse(stdout);
        Assert.Equal(JsonValueKind.Object, document.RootElement.ValueKind);
    }

    [Fact]
    public void Main_DirMode_SharedKeyNotOverriddenIsNotReported()
    {
        WriteFile("appsettings.json", """{ "Shared": "same" }""");
        WriteFile("appsettings.Development.json", """{ "Name": "dev" }""");
        WriteFile("appsettings.Production.json", """{ "Name": "prod" }""");

        var (exitCode, stdout, _) = Run("dir", "--dir", _tempDir, "--envs", "Development,Production", "--format", "json", "--fail-on", "any");

        Assert.Equal(ExitDifferencesFound, exitCode);
        Assert.DoesNotContain("Shared", stdout);
    }

    [Fact]
    public void Main_DirMode_EnvironmentOverrideIsReportedAsChanged()
    {
        WriteFile("appsettings.json", """{ "Logging": "Info" }""");
        WriteFile("appsettings.Development.json", """{ "Logging": "Debug" }""");
        WriteFile("appsettings.Production.json", """{ "Logging": "Warning" }""");

        var (exitCode, stdout, _) = Run("dir", "--dir", _tempDir, "--envs", "Development,Production", "--format", "json");

        Assert.Equal(ExitSuccess, exitCode);
        using var document = JsonDocument.Parse(stdout);
        var entries = document.RootElement.GetProperty("Entries");
        Assert.Equal(1, entries.GetArrayLength());
        Assert.Equal("Changed", entries[0].GetProperty("Kind").GetString());
        Assert.Equal("Logging", entries[0].GetProperty("Key").GetString());
    }

    [Fact]
    public void Main_DirModeThreeEnvironments_FailOnAnyReturnsDifferencesFound()
    {
        WriteFile("appsettings.Development.json", """{ "Name": "a" }""");
        WriteFile("appsettings.Staging.json", """{ "Name": "a" }""");
        WriteFile("appsettings.Production.json", """{ "Name": "b" }""");

        var (exitCode, _, _) = Run("dir", "--dir", _tempDir, "--envs", "Development,Staging,Production", "--format", "json", "--fail-on", "any");

        Assert.Equal(ExitDifferencesFound, exitCode);
    }

    [Fact]
    public void Main_EmptyTargetFile_TreatedAsEmptyWithWarning()
    {
        var baseFile = WriteFile("base.json", """{ "Name": "a" }""");
        var targetFile = WriteFile("target.json", "   \n  ");

        var (exitCode, stdout, stderr) = Run("diff", baseFile, targetFile, "--format", "json");

        Assert.Equal(ExitSuccess, exitCode);
        Assert.Contains("is empty or whitespace only; treating as empty configuration.", stderr);
        using var document = JsonDocument.Parse(stdout);
        Assert.Equal(JsonValueKind.Object, document.RootElement.ValueKind);
    }

    [Fact]
    public void Main_SelfTest_PrintsOneLinePerCheckAndSummary()
    {
        var (exitCode, stdout, _) = Run("--selftest");

        Assert.Equal(ExitSuccess, exitCode);

        var lines = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var checkLines = lines.Where(line => line.StartsWith("PASS ", StringComparison.Ordinal) || line.StartsWith("FAIL ", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(checkLines);

        var summary = Regex.Match(stdout, @"(\d+) of (\d+) checks passed\.");
        Assert.True(summary.Success, "Summary line not found in selftest output.");
        Assert.Equal(checkLines.Length, int.Parse(summary.Groups[2].Value));
        Assert.Equal(checkLines.Length, int.Parse(summary.Groups[1].Value));
    }

    private string WriteFile(string name, string content)
    {
        var path = Path.Combine(_tempDir, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static int CountEntries(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("Entries").GetArrayLength();
    }

    private static (int ExitCode, string Stdout, string Stderr) Run(params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        Console.SetOut(stdout);
        Console.SetError(stderr);
        var exitCode = Program.Main(args);
        return (exitCode, stdout.ToString(), stderr.ToString());
    }
}
