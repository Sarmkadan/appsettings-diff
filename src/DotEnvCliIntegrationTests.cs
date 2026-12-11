using System;
using System.IO;
using System.Text.Json;
using Xunit;

namespace AppsettingsDiff;

/// <summary>
/// End-to-end checks that .env files are compared under the same "Section:Key" names as JSON
/// (<c>Logging__LogLevel__Default</c> in a .env file matches <c>Logging:LogLevel:Default</c> in JSON).
/// Console writers are process-global, so these tests share <see cref="ProgramConsoleCollection"/>.
/// </summary>
[Collection(ProgramConsoleCollection.Name)]
public class DotEnvCliIntegrationTests : IDisposable
{
    private const int ExitSuccess = 0;
    private const int ExitDifferencesFound = 1;

    private const string BaseJson = """
        {
          "Logging": { "LogLevel": { "Default": "Information" } },
          "ConnectionStrings": { "Default": "Server=shared" }
        }
        """;

    private readonly string _tempDir;
    private readonly TextWriter _originalOut;
    private readonly TextWriter _originalErr;

    public DotEnvCliIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "appsettings-diff-dotenv-" + Guid.NewGuid().ToString("N"));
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
    public void Diff_JsonAgainstEquivalentDotEnv_ReportsNoDifferences()
    {
        var baseFile = WriteFile("appsettings.json", BaseJson);
        var targetFile = WriteFile("prod.env", """
            Logging__LogLevel__Default=Information
            ConnectionStrings__Default=Server=shared
            """);

        var (exitCode, stdout, _) = Run("diff", baseFile, targetFile, "--format", "json", "--fail-on", "any");

        Assert.Equal(ExitSuccess, exitCode);
        Assert.Equal(0, CountEntries(stdout));
    }

    [Fact]
    public void Diff_ChangedDotEnvValue_ReportedAsChangedUnderColonKey()
    {
        var baseFile = WriteFile("appsettings.json", BaseJson);
        var targetFile = WriteFile("prod.env", """
            Logging__LogLevel__Default=Warning
            ConnectionStrings__Default=Server=shared
            """);

        var (exitCode, stdout, _) = Run("diff", baseFile, targetFile, "--format", "json", "--fail-on", "any");

        Assert.Equal(ExitDifferencesFound, exitCode);
        using var document = JsonDocument.Parse(stdout);
        var entries = document.RootElement.GetProperty("Entries");
        Assert.Equal(1, entries.GetArrayLength());
        Assert.Equal("Changed", entries[0].GetProperty("Kind").GetString());
        Assert.Equal("Logging:LogLevel:Default", entries[0].GetProperty("Key").GetString());
    }

    [Fact]
    public void DirMode_EnvironmentDotEnvOverridesSharedJsonValue()
    {
        WriteFile("appsettings.json", BaseJson);
        WriteFile("appsettings.Development.json", BaseJson);
        WriteFile("appsettings.Production.env", """
            ConnectionStrings__Default=Server=production
            """);

        var (exitCode, stdout, _) = Run("dir", "--dir", _tempDir, "--envs", "Development,Production", "--format", "json", "--fail-on", "any");

        Assert.Equal(ExitDifferencesFound, exitCode);
        using var document = JsonDocument.Parse(stdout);
        var entries = document.RootElement.GetProperty("Entries");
        Assert.Equal(1, entries.GetArrayLength());
        Assert.Equal("Changed", entries[0].GetProperty("Kind").GetString());
        Assert.Equal("ConnectionStrings:Default", entries[0].GetProperty("Key").GetString());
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
