using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace AppsettingsDiff;

/// <summary>
/// Tests that JSON Patch output is a valid RFC 6902 document: removes carry no value, replaces carry the
/// real new value, scalars keep their JSON type, and sensitive values stay redacted.
/// </summary>
public class JsonPatchDiffReportWriterTests
{
    private readonly SensitiveKeyDetector _detector = new();

    private static string Render(DiffReportWriterBase writer, DiffResult result)
    {
        using var stringWriter = new StringWriter();
        writer.WriteJsonPatch(result, stringWriter);
        return stringWriter.ToString();
    }

    private static DiffResult CreateResult(params DiffEntry[] entries)
    {
        var result = new DiffResult { BasePath = "base.json", TargetPath = "target.json" };
        result.Entries.AddRange(entries);
        return result;
    }

    /// <summary>
    /// A remove operation must not carry a value, and the removed (even secret) value must not leak into the patch.
    /// </summary>
    [Fact]
    public void Remove_HasNoValueProperty_AndDoesNotLeakRemovedSecret()
    {
        var result = CreateResult(new DiffEntry
        {
            Kind = DiffKind.Removed,
            Key = "ConnectionStrings:Default:Password",
            OldValue = "OldSecret!42",
            IsSensitive = true
        });

        var output = Render(new JsonPatchDiffReportWriter(_detector, showSecrets: true), result);

        Assert.DoesNotContain("OldSecret!42", output);
        using var doc = JsonDocument.Parse(output);
        var op = doc.RootElement[0];
        Assert.Equal("remove", op.GetProperty("op").GetString());
        Assert.Equal("/ConnectionStrings/Default/Password", op.GetProperty("path").GetString());
        Assert.False(op.TryGetProperty("value", out _));
    }

    /// <summary>
    /// A type change is a plain replace carrying the new value, with no type marker written into the config.
    /// </summary>
    [Fact]
    public void TypeChanged_IsPlainReplace_WithNewValue()
    {
        var result = CreateResult(new DiffEntry
        {
            Kind = DiffKind.TypeChanged,
            Key = "Server:Port",
            OldValue = "8080",
            NewValue = "eight thousand",
            OldType = "number",
            NewType = "string"
        });

        var output = Render(new JsonPatchDiffReportWriter(_detector), result);

        Assert.DoesNotContain("TYPE_CHANGED", output);
        using var doc = JsonDocument.Parse(output);
        var op = doc.RootElement[0];
        Assert.Equal("replace", op.GetProperty("op").GetString());
        Assert.Equal("/Server/Port", op.GetProperty("path").GetString());
        Assert.Equal(JsonValueKind.String, op.GetProperty("value").ValueKind);
        Assert.Equal("eight thousand", op.GetProperty("value").GetString());
    }

    /// <summary>
    /// Values whose text is a JSON number or boolean are written as that JSON type, including case-insensitive booleans.
    /// </summary>
    [Fact]
    public void NumbersAndBooleans_AreEmittedWithJsonTypes()
    {
        var result = CreateResult(
            new DiffEntry { Kind = DiffKind.Added, Key = "Server:Port", NewValue = "8080" },
            new DiffEntry { Kind = DiffKind.Added, Key = "Feature:Enabled", NewValue = "True" },
            new DiffEntry { Kind = DiffKind.Changed, Key = "Limits:Ratio", OldValue = "1", NewValue = "-2.5e+3" },
            new DiffEntry { Kind = DiffKind.Added, Key = "Title", NewValue = "08080" },
            new DiffEntry { Kind = DiffKind.Added, Key = "Padded", NewValue = " 8080" });

        var output = Render(new JsonPatchDiffReportWriter(_detector), result);

        using var doc = JsonDocument.Parse(output);
        var ops = doc.RootElement.EnumerateArray().ToArray();
        Assert.Equal(JsonValueKind.Number, ops[0].GetProperty("value").ValueKind);
        Assert.Equal(8080, ops[0].GetProperty("value").GetInt32());
        Assert.Equal(JsonValueKind.True, ops[1].GetProperty("value").ValueKind);
        Assert.Equal(JsonValueKind.Number, ops[2].GetProperty("value").ValueKind);
        Assert.Equal(-2500, ops[2].GetProperty("value").GetDouble());
        Assert.Equal(JsonValueKind.String, ops[3].GetProperty("value").ValueKind);
        Assert.Equal(JsonValueKind.String, ops[4].GetProperty("value").ValueKind);
    }

    /// <summary>
    /// A sensitive added value is replaced by the redaction token unless secrets are shown.
    /// </summary>
    [Fact]
    public void SensitiveAdded_IsRedacted_UnlessShowSecrets()
    {
        var result = CreateResult(new DiffEntry
        {
            Kind = DiffKind.Added,
            Key = "ApiKey:Token",
            NewValue = "sk_live_abc123",
            IsSensitive = true
        });

        var redacted = Render(new JsonPatchDiffReportWriter(_detector, showSecrets: false), result);
        Assert.DoesNotContain("sk_live_abc123", redacted);
        using (var doc = JsonDocument.Parse(redacted))
        {
            Assert.Equal("[REDACTED]", doc.RootElement[0].GetProperty("value").GetString());
        }

        var shown = Render(new JsonPatchDiffReportWriter(_detector, showSecrets: true), result);
        using var shownDoc = JsonDocument.Parse(shown);
        Assert.Equal("sk_live_abc123", shownDoc.RootElement[0].GetProperty("value").GetString());
    }

    /// <summary>
    /// A sensitive numeric value is redacted to a string token, not emitted as a number.
    /// </summary>
    [Fact]
    public void SensitiveNumericValue_IsRedactedAsString()
    {
        var result = CreateResult(new DiffEntry
        {
            Kind = DiffKind.Added,
            Key = "Account:Pin",
            NewValue = "1234",
            IsSensitive = true
        });

        var output = Render(new JsonPatchDiffReportWriter(_detector), result);

        using var doc = JsonDocument.Parse(output);
        var value = doc.RootElement[0].GetProperty("value");
        Assert.Equal(JsonValueKind.String, value.ValueKind);
        Assert.Equal("[REDACTED]", value.GetString());
    }

    /// <summary>
    /// The class-based and DiffReportWriter-based JSON Patch writers share one implementation and must produce identical output.
    /// </summary>
    [Fact]
    public void BothWriters_ProduceByteIdenticalOutput()
    {
        var result = CreateResult(
            new DiffEntry { Kind = DiffKind.Added, Key = "Server:Port", NewValue = "8080" },
            new DiffEntry { Kind = DiffKind.Removed, Key = "Old/Section:Key~1", OldValue = "gone" },
            new DiffEntry { Kind = DiffKind.Changed, Key = "Feature:Enabled", OldValue = "false", NewValue = "TRUE" },
            new DiffEntry
            {
                Kind = DiffKind.TypeChanged,
                Key = "Db:Timeout",
                OldValue = "30",
                NewValue = "thirty",
                OldType = "number",
                NewType = "string"
            },
            new DiffEntry { Kind = DiffKind.Added, Key = "ApiKey:Token", NewValue = "sk_live_abc123", IsSensitive = true });

        foreach (var showSecrets in new[] { false, true })
        {
            var classOutput = Render(new JsonPatchDiffReportWriter(_detector, showSecrets), result);
            var registryOutput = Render(new DiffReportWriter(_detector, showSecrets), result);

            Assert.Equal(classOutput, registryOutput);
        }
    }
}
