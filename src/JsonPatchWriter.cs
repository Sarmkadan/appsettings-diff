using System;
using System.IO;
using System.Text.Json;

namespace AppsettingsDiff;

/// <summary>
/// Streams a <see cref="DiffResult"/> as an RFC 6902 JSON Patch array. This is the single implementation
/// behind every writer that exposes JSON Patch output, so their documents stay byte-identical.
/// </summary>
internal static class JsonPatchWriter
{
    /// <summary>
    /// Writes the JSON Patch document for <paramref name="result"/> to <paramref name="writer"/>.
    /// Added keys become "add", Removed keys become "remove" (path only, no value), and Changed or
    /// TypeChanged keys become "replace". Added and replaced operations carry the new value, typed as
    /// a JSON number or boolean when its text is one, otherwise as a string.
    /// </summary>
    /// <param name="result">The diff result to convert.</param>
    /// <param name="writer">The destination writer.</param>
    /// <param name="redact">Applies the writer's redaction policy to a value, given its sensitivity flag.</param>
    /// <exception cref="ArgumentException">Thrown if a config key does not map to a valid JSON Pointer path.</exception>
    internal static void Write(DiffResult result, TextWriter writer, Func<string?, bool, string> redact)
    {
        using var stream = new Utf8TextWriterStream(writer);
        var jsonOptions = new JsonWriterOptions { Indented = true };
        using var jsonWriter = new Utf8JsonWriter(stream, jsonOptions);

        jsonWriter.WriteStartArray();

        var entriesSinceFlush = 0;
        foreach (var entry in result.Entries)
        {
            var path = JsonPatchOperation.FromConfigKey(entry.Key);
            if (!IsValidPath(path))
            {
                throw new ArgumentException("Invalid path", nameof(entry.Key));
            }

            jsonWriter.WriteStartObject();

            if (entry.Kind == DiffKind.Removed)
            {
                jsonWriter.WriteString("op", "remove");
                jsonWriter.WriteString("path", path);
            }
            else
            {
                jsonWriter.WriteString("op", entry.Kind == DiffKind.Added ? "add" : "replace");
                jsonWriter.WriteString("path", path);
                WriteValue(jsonWriter, redact(entry.NewValue, entry.IsSensitive));
            }

            jsonWriter.WriteEndObject();

            // Flush the underlying buffer periodically so memory use for very large diffs
            // stays bounded instead of growing with the full patch size before a single
            // flush at the very end.
            if (++entriesSinceFlush >= 512)
            {
                jsonWriter.Flush();
                entriesSinceFlush = 0;
            }
        }

        jsonWriter.WriteEndArray();
    }

    private static void WriteValue(Utf8JsonWriter jsonWriter, string value)
    {
        jsonWriter.WritePropertyName("value");

        if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase))
        {
            jsonWriter.WriteBooleanValue(true);
        }
        else if (string.Equals(value, "false", StringComparison.OrdinalIgnoreCase))
        {
            jsonWriter.WriteBooleanValue(false);
        }
        else if (IsJsonNumber(value))
        {
            jsonWriter.WriteRawValue(value, skipInputValidation: true);
        }
        else
        {
            jsonWriter.WriteStringValue(value);
        }
    }

    /// <summary>
    /// Checks the text against the RFC 8259 number grammar without leading or trailing whitespace.
    /// </summary>
    private static bool IsJsonNumber(string text)
    {
        var i = 0;
        var n = text.Length;

        if (i < n && text[i] == '-')
        {
            i++;
        }

        if (i >= n)
        {
            return false;
        }

        if (text[i] == '0')
        {
            i++;
        }
        else if (text[i] is >= '1' and <= '9')
        {
            SkipDigits(text, ref i);
        }
        else
        {
            return false;
        }

        if (i < n && text[i] == '.')
        {
            i++;
            if (!SkipDigits(text, ref i))
            {
                return false;
            }
        }

        if (i < n && (text[i] == 'e' || text[i] == 'E'))
        {
            i++;
            if (i < n && (text[i] == '+' || text[i] == '-'))
            {
                i++;
            }

            if (!SkipDigits(text, ref i))
            {
                return false;
            }
        }

        return i == n;
    }

    private static bool SkipDigits(string text, ref int index)
    {
        var start = index;
        while (index < text.Length && char.IsAsciiDigit(text[index]))
        {
            index++;
        }

        return index > start;
    }

    private static bool IsValidPath(string path)
    {
        // Simple validation for now, can be improved based on specific requirements
        return !string.IsNullOrWhiteSpace(path) && path.StartsWith("/");
    }
}
