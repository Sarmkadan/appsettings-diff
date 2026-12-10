using System;
using System.IO;
using Xunit;

namespace AppsettingsDiff;

/// <summary>
/// Shares the console-redirection tests in one non-parallel collection, since they swap <see cref="Console.Out"/> and <see cref="Console.Error"/>.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public static class ProgramConsoleCollection
{
    /// <summary>The xUnit collection name.</summary>
    public const string Name = "ProgramConsole";
}

/// <summary>
/// Verifies that <see cref="Program.Main"/> returns exit code 2 with an <c>Error:</c> line on stderr
/// for expected failures instead of letting the exception escape.
/// </summary>
[Collection(ProgramConsoleCollection.Name)]
public class ProgramErrorHandlingTests : IDisposable
{
    private const int ExitSuccess = 0;
    private const int ExitError = 2;

    private readonly string _tempDir;
    private readonly TextWriter _originalOut;
    private readonly TextWriter _originalErr;

    public ProgramErrorHandlingTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "appsettings-diff-tests-" + Guid.NewGuid().ToString("N"));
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
    public void Main_WithoutFormat_UsesConsoleAndReturnsSuccess()
    {
        var baseFile = WriteFile("base.json", """{ "Name": "a" }""");
        var targetFile = WriteFile("target.json", """{ "Name": "b" }""");

        var (exitCode, stdout, stderr) = Run(baseFile, targetFile);

        Assert.Equal(ExitSuccess, exitCode);
        Assert.Contains("Diff between", stdout);
        Assert.Equal(string.Empty, stderr);
    }

    [Fact]
    public void Main_WithUnknownFormat_ReturnsError()
    {
        var baseFile = WriteFile("base.json", """{ "Name": "a" }""");
        var targetFile = WriteFile("target.json", """{ "Name": "a" }""");

        var (exitCode, _, stderr) = Run(baseFile, targetFile, "--format", "bogus");

        Assert.Equal(ExitError, exitCode);
        Assert.StartsWith("Error: ", stderr);
    }

    [Fact]
    public void Main_WithMalformedJson_ReturnsError()
    {
        var baseFile = WriteFile("base.json", "{ not valid json");
        var targetFile = WriteFile("target.json", """{ "Name": "a" }""");

        var (exitCode, _, stderr) = Run(baseFile, targetFile);

        Assert.Equal(ExitError, exitCode);
        Assert.StartsWith("Error: ", stderr);
    }

    [Fact]
    public void Main_DirWithSingleEnv_ReturnsError()
    {
        WriteFile("appsettings.Production.json", """{ "Name": "a" }""");

        var (exitCode, _, stderr) = Run("dir", "--dir", _tempDir, "--envs", "Production");

        Assert.Equal(ExitError, exitCode);
        Assert.StartsWith("Error: ", stderr);
    }

    [Fact]
    public void Main_DirWithMissingEnvFile_ReturnsError()
    {
        WriteFile("appsettings.Production.json", """{ "Name": "a" }""");

        var (exitCode, _, stderr) = Run("dir", "--dir", _tempDir, "--envs", "Production,Staging");

        Assert.Equal(ExitError, exitCode);
        Assert.StartsWith("Error: ", stderr);
    }

    private string WriteFile(string name, string content)
    {
        var path = Path.Combine(_tempDir, name);
        File.WriteAllText(path, content);
        return path;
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
