using System;
using System.Text.Json;

namespace AppsettingsDiff;

/// <summary>
/// Generates JSON Patch (RFC 6902) representations of diffs.
/// Each difference is converted to a JSON Patch operation:
/// - Added keys become "add" operations
/// - Removed keys become "remove" operations with no "value" member
/// - Changed and TypeChanged keys become "replace" operations carrying the new value
/// Values that are valid JSON numbers or booleans are written as such; all others as strings.
/// Sensitive values are redacted unless <c>showSecrets</c> is true.
/// </summary>
public sealed class JsonPatchDiffReportWriter : DiffReportWriterBase
{
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 128
    };

    /// <summary>
    /// Initializes a new instance of the <see cref="JsonPatchDiffReportWriter"/> class.
    /// </summary>
    /// <param name="detector">Detector used to identify sensitive keys.</param>
    /// <param name="showSecrets">When <see langword="true"/>, sensitive values are written verbatim instead of redacted.</param>
    /// <param name="maskSensitive">When <see langword="true"/>, sensitive values are masked with *** instead of showing [REDACTED].</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="detector"/> is <see langword="null"/>.</exception>
    public JsonPatchDiffReportWriter(SensitiveKeyDetector detector, bool showSecrets = false, bool maskSensitive = false)
        : base(detector, showSecrets, maskSensitive)
    {
    }

    /// <summary>
    /// Writes a colour‑coded table to the console.
    /// </summary>
    public override void WriteConsole(DiffResult result, bool noColor = false)
    {
        throw new NotSupportedException("JsonPatchDiffReportWriter only supports JSON Patch output. Use ConsoleDiffReportWriter for console output.");
    }

    /// <summary>
    /// Writes a GitHub‑flavored markdown report to the supplied writer.
    /// </summary>
    public override void WriteMarkdown(DiffResult result, System.IO.TextWriter writer)
    {
        throw new NotSupportedException("JsonPatchDiffReportWriter only supports JSON Patch output. Use MarkdownDiffReportWriter for markdown output.");
    }

    /// <summary>
    /// Writes a self-contained HTML report to the supplied writer.
    /// </summary>
    public override void WriteHtml(DiffResult result, System.IO.TextWriter writer)
    {
        throw new NotSupportedException("JsonPatchDiffReportWriter only supports JSON Patch output. Use HtmlDiffReportWriter for HTML output.");
    }

    /// <summary>
    /// Generates a JSON Patch (RFC 6902) representation of the diff.
    /// Each difference is converted to a JSON Patch operation:
    /// - Added keys become "add" operations
    /// - Removed keys become "remove" operations with no "value" member
    /// - Changed and TypeChanged keys become "replace" operations carrying the new value
    /// Values that are valid JSON numbers or booleans are written as such; all others as strings.
    /// Sensitive values are redacted unless <c>showSecrets</c> is true.
    /// </summary>
    /// <param name="result">The diff result to convert.</param>
    /// <param name="writer">The destination writer.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="result"/> or <paramref name="writer"/> is <see langword="null"/>.</exception>
    public override void WriteJsonPatch(DiffResult result, System.IO.TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(writer);

        JsonPatchWriter.Write(result, writer, Redact);
    }
}
