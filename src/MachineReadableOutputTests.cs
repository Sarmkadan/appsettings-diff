using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Xunit;

namespace AppsettingsDiff;

/// <summary>
/// Verifies that machine-readable output stays parseable: the <c>summary-json</c> format matches the library writer,
/// and schema violations never reach stdout for non-console formats.
/// </summary>
[Collection(ProgramConsoleCollection.Name)]
public class MachineReadableOutputTests : IDisposable
{
    private readonly string _tempDir;
    private readonly TextWriter _originalOut;
    private readonly TextWriter _originalErr;

    public MachineReadableOutputTests()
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
    public void SummaryJsonFormatWriter_WithTypeChangedEntry_ReportsTypeChangedCountAndKey()
    {
        var result = new DiffResult();
        result.Entries.Add(new DiffEntry { Kind = DiffKind.TypeChanged, Key = "Port", OldType = "string", NewType = "int" });
        var writer = DiffReportWriterRegistry.Create("summary-json", new SensitiveKeyDetector());
        var formatWriter = DiffReportWriterRegistry.GetFormatWriter("summary-json");

        var stdout = new StringWriter();
        Console.SetOut(stdout);
        formatWriter(writer, result, new List<SchemaViolation>(), true);

        using var doc = JsonDocument.Parse(stdout.ToString());
        Assert.Equal(1, doc.RootElement.GetProperty("typeChanged").GetInt32());
        Assert.Equal("Port", Assert.Single(doc.RootElement.GetProperty("typeChangedKeys").EnumerateArray()).GetString());
    }

    [Fact]
    public void Main_JsonFormatWithSchemaViolation_KeepsStdoutParseableAndWritesViolationToStderr()
    {
        var baseFile = WriteFile("base.json", """{ "Name": "a" }""");
        var targetFile = WriteFile("target.json", """{ "Name": "b" }""");
        var schemaFile = WriteFile("schema.json", """{ "RequiredKeys": [ "Missing:Key" ], "TypeHints": {} }""");

        var stdout = new StringWriter();
        var stderr = new StringWriter();
        Console.SetOut(stdout);
        Console.SetError(stderr);
        Program.Main(new[] { "--format", "json", "--schema", schemaFile, baseFile, targetFile });

        using var doc = JsonDocument.Parse(stdout.ToString());
        Assert.DoesNotContain(Messages.SchemaViolationsHeader, stdout.ToString());
        Assert.Contains(Messages.SchemaViolationsHeader, stderr.ToString());
        Assert.Contains("Missing:Key", stderr.ToString());
    }

    private string WriteFile(string name, string content)
    {
        var path = Path.Combine(_tempDir, name);
        File.WriteAllText(path, content);
        return path;
    }
}
