using System;
using System.IO;
using System.Text;
using Xunit;

namespace AppsettingsDiff;

/// <summary>
/// Verifies that a failed HTML report write never deletes the compared config file,
/// even when <see cref="DiffResult.TargetPath"/> points at it.
/// </summary>
public class HtmlDiffReportWriterIoFailureTests
{
    /// <summary>
    /// A TextWriter whose Write always throws the supplied exception.
    /// </summary>
    private sealed class FailingTextWriter : TextWriter
    {
        private readonly Exception _exception;

        public FailingTextWriter(Exception exception) => _exception = exception;

        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(string? value) => throw _exception;

        public override void Write(char value) => throw _exception;
    }

    private static DiffResult CreateResult(string targetPath)
    {
        var result = new DiffResult
        {
            BasePath = "base.json",
            TargetPath = targetPath
        };

        result.Entries.Add(new DiffEntry
        {
            Kind = DiffKind.Added,
            Key = "AppSettings:Title",
            NewValue = "Hello",
            IsSensitive = false
        });

        return result;
    }

    private static void AssertWriteFailureKeepsTargetFile(Exception failure)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "appsettings-diff-io-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var targetFile = Path.Combine(tempDir, "appsettings.Production.json");
            File.WriteAllText(targetFile, "{\"AppSettings\":{\"Title\":\"Hello\"}}");

            var writer = new HtmlDiffReportWriter(new SensitiveKeyDetector());
            var result = CreateResult(targetFile);

            var thrown = Assert.Throws<ReportWriteException>(() =>
                writer.WriteHtml(result, new FailingTextWriter(failure)));

            Assert.Same(failure, thrown.InnerException);
            Assert.True(File.Exists(targetFile), "The compared config file must not be deleted after a report write failure.");
            Assert.Equal("{\"AppSettings\":{\"Title\":\"Hello\"}}", File.ReadAllText(targetFile));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    /// An IOException during the report write (e.g. closed pipe or full disk) must not delete the target config.
    /// </summary>
    [Fact]
    public void WriteHtml_IOException_DoesNotDeleteTargetConfigFile()
    {
        AssertWriteFailureKeepsTargetFile(new IOException("Broken pipe"));
    }

    /// <summary>
    /// An UnauthorizedAccessException during the report write must not delete the target config.
    /// </summary>
    [Fact]
    public void WriteHtml_UnauthorizedAccessException_DoesNotDeleteTargetConfigFile()
    {
        AssertWriteFailureKeepsTargetFile(new UnauthorizedAccessException("Access denied"));
    }
}
