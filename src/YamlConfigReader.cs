using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AppsettingsDiff
{
    /// <summary>
    /// Provides methods for reading YAML configuration files.
    /// </summary>
    public static class YamlConfigReader
    {
        /// <summary>
        /// Reads a YAML configuration file from the specified path.
        /// </summary>
        /// <param name="path">The path to the YAML file.</param>
        /// <returns>A dictionary representing the YAML configuration.</returns>
        /// <exception cref="FileNotFoundException">Thrown if the YAML file is not found.</exception>
        /// <exception cref="FormatException">Thrown when the YAML file contains malformed constructs such as duplicate anchors, unresolvable or recursive aliases.</exception>
        public static Dictionary<string, string> ReadFile(string path)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("YAML file not found", path);

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

            try
            {
                return Parse(reader);
            }
            catch (NotSupportedException ex)
            {
                // Re‑throw as a clearer format exception that includes the file name.
                throw new FormatException($"Malformed YAML in file '{path}': {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Parses a YAML configuration string into a dictionary.
        /// Nested mappings are flattened to "Section:Key" paths and list items to "Key:index" (zero-based).
        /// </summary>
        /// <param name="yamlContent">The YAML configuration string.</param>
        /// <returns>A dictionary representing the YAML configuration.</returns>
        /// <exception cref="ArgumentNullException">Thrown if <paramref name="yamlContent"/> is <see langword="null"/>.</exception>
        /// <exception cref="NotSupportedException">Thrown if the YAML uses anchors, aliases or block scalars.</exception>
        /// <exception cref="FormatException">Thrown if a non-empty line is neither a mapping nor a list item.</exception>
        public static Dictionary<string, string> Parse(string yamlContent)
        {
            if (yamlContent == null) throw new ArgumentNullException(nameof(yamlContent));
            using var reader = new StringReader(yamlContent);
            return Parse(reader);
        }

        /// <summary>
        /// Parses a YAML configuration from the specified TextReader.
        /// Nested mappings are flattened to "Section:Key" paths and list items to "Key:index" (zero-based).
        /// </summary>
        /// <param name="reader">The TextReader to read the YAML configuration from.</param>
        /// <returns>A dictionary representing the YAML configuration.</returns>
        /// <exception cref="ArgumentNullException">Thrown if <paramref name="reader"/> is <see langword="null"/>.</exception>
        /// <exception cref="NotSupportedException">Thrown if the YAML uses anchors, aliases or block scalars.</exception>
        /// <exception cref="FormatException">Thrown if a non-empty line is neither a mapping nor a list item.</exception>
        public static Dictionary<string, string> Parse(TextReader reader)
        {
            if (reader == null)
                throw new ArgumentNullException(nameof(reader));

            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // frames[0] is the root; every later frame is a mapping key or a list item on the path to the current line.
            var frames = new List<Frame> { new Frame(-1, string.Empty) };

            string line;
            while ((line = reader.ReadLine()) != null)
            {
                // We have the line without the line ending (because ReadLine removes it).

                var trimmedLine = line.TrimEnd();
                if (string.IsNullOrWhiteSpace(trimmedLine) || trimmedLine.TrimStart().StartsWith('#'))
                    continue;

                int indent = GetIndentLevel(trimmedLine);
                string content = trimmedLine.TrimStart();

                if (content == "-" || content.StartsWith("- ", StringComparison.Ordinal))
                {
                    ProcessListItem(result, frames, content.Length > 1 ? content[1..].TrimStart() : string.Empty, indent, line);
                }
                else
                {
                    ProcessKey(result, frames, content, indent, line);
                }
            }

            return result;
        }

        /// <summary>
        /// Handles a mapping line (<c>key: value</c>) at the given indentation level.
        /// </summary>
        /// <param name="result">The dictionary being populated.</param>
        /// <param name="frames">The current path, outermost first; updated in place.</param>
        /// <param name="content">The line content without leading whitespace.</param>
        /// <param name="indent">The indentation level of the line.</param>
        /// <param name="line">The original line, used in error messages.</param>
        /// <exception cref="FormatException">Thrown if the line has no colon.</exception>
        private static void ProcessKey(Dictionary<string, string> result, List<Frame> frames, string content, int indent, string line)
        {
            // Drop frames that belong to deeper or sibling branches.
            PopFramesFrom(frames, 2 * indent);

            int colonIndex = content.IndexOf(':');
            if (colonIndex == -1)
                throw new FormatException($"Invalid YAML line: {line}");

            string key = content.Substring(0, colonIndex).Trim();
            string value = NormalizeValue(content.Substring(colonIndex + 1).Trim());

            string fullKeyPath = BuildKey(frames);
            string newKeyPath = fullKeyPath.Length == 0 ? key : $"{fullKeyPath}:{key}";

            // Check for duplicate key at the current level
            var siblings = frames[^1].ChildKeys;
            if (siblings.Contains(key))
            {
                Console.Error.WriteLine($"Warning: Duplicate key '{newKeyPath}' found. Last value will be used.");
            }
            else
            {
                siblings.Add(key);
            }

            RemoveSectionEntry(result, fullKeyPath);

            frames.Add(new Frame(2 * indent, key));
            result[BuildKey(frames)] = value;
        }

        /// <summary>
        /// Handles a list item (<c>- value</c> or <c>- key: value</c>) at the given indentation level.
        /// The item belongs to the nearest enclosing key, which may sit at the dash's indent or one level above it.
        /// </summary>
        /// <param name="result">The dictionary being populated.</param>
        /// <param name="frames">The current path, outermost first; updated in place.</param>
        /// <param name="rest">The text after the dash, with leading whitespace removed; may be empty.</param>
        /// <param name="indent">The indentation level of the dash.</param>
        /// <param name="line">The original line, used in error messages.</param>
        private static void ProcessListItem(Dictionary<string, string> result, List<Frame> frames, string rest, int indent, string line)
        {
            // A list item sits between its owner's depth (2 * indent or 2 * (indent - 1)) and its content's depth.
            int dashDepth = 2 * indent + 1;
            PopFramesFrom(frames, dashDepth);

            var owner = frames[^1];
            string ownerKey = BuildKey(frames);
            int index = owner.NextListIndex++;
            string itemKey = ownerKey.Length == 0 ? $"{index}" : $"{ownerKey}:{index}";

            RemoveSectionEntry(result, ownerKey);
            frames.Add(new Frame(dashDepth, $"{index}"));

            if (IsMappingEntry(rest))
            {
                // "- name: a" starts a mapping whose keys sit one level deeper than the dash.
                ProcessKey(result, frames, rest, indent + 1, line);
            }
            else
            {
                result[itemKey] = NormalizeValue(rest);
            }
        }

        /// <summary>
        /// Determines whether the text after a list dash is a mapping entry (<c>key: value</c> or <c>key:</c>)
        /// rather than a scalar.
        /// </summary>
        /// <param name="text">The text after the dash.</param>
        /// <returns><see langword="true"/> if the text starts with an unquoted key followed by a colon; otherwise <see langword="false"/>.</returns>
        private static bool IsMappingEntry(string text)
        {
            if (text.Length == 0 || text[0] is '"' or '\'' or '#')
                return false;

            int colonIndex = text.IndexOf(':');
            return colonIndex > 0 && (colonIndex == text.Length - 1 || text[colonIndex + 1] == ' ');
        }

        /// <summary>
        /// Removes frames at or below the given depth, keeping the root.
        /// </summary>
        /// <param name="frames">The current path; updated in place.</param>
        /// <param name="depth">The smallest depth to remove.</param>
        private static void PopFramesFrom(List<Frame> frames, int depth)
        {
            while (frames.Count > 1 && frames[^1].Depth >= depth)
                frames.RemoveAt(frames.Count - 1);
        }

        /// <summary>
        /// Strips a trailing inline comment and matching surrounding quotes from a scalar value.
        /// </summary>
        /// <param name="value">The raw scalar value.</param>
        /// <returns>The normalized scalar value.</returns>
        /// <exception cref="NotSupportedException">Thrown if the value is an anchor, alias or block scalar.</exception>
        private static string NormalizeValue(string value)
        {
            if (value.Length == 0)
                return value;

            if (value[0] is '&' or '*' or '|' or '>')
                throw new NotSupportedException("Anchors, aliases and block scalars are not supported");

            if (value[0] is '"' or '\'')
            {
                // A quoted scalar ends at its closing quote; only whitespace and a comment may follow it.
                int closingIndex = FindClosingQuote(value);
                if (closingIndex > 0)
                {
                    string rest = value[(closingIndex + 1)..].TrimStart();
                    if (rest.Length == 0 || rest[0] == '#')
                        return value[1..closingIndex];
                }
            }

            int commentIndex = value.IndexOf(" #", StringComparison.Ordinal);
            if (commentIndex >= 0)
                value = value[..commentIndex].TrimEnd();

            return value;
        }

        /// <summary>
        /// Finds the quote that closes the scalar opened by the first character of a value.
        /// Backslash escapes are honoured inside double quotes.
        /// </summary>
        /// <param name="value">The raw scalar value, starting with a quote character.</param>
        /// <returns>The index of the closing quote, or -1 if the quote is never closed.</returns>
        private static int FindClosingQuote(string value)
        {
            char quote = value[0];
            for (int i = 1; i < value.Length; i++)
            {
                if (quote == '"' && value[i] == '\\')
                    i++;
                else if (value[i] == quote)
                    return i;
            }
            return -1;
        }

        /// <summary>
        /// Removes a previously recorded empty entry for a key that turned out to be a section
        /// (a parent of nested keys or list items), matching how JSON configuration is flattened.
        /// </summary>
        /// <param name="result">The dictionary containing the YAML configuration.</param>
        /// <param name="parentKey">The parent key to remove the empty entry for.</param>
        private static void RemoveSectionEntry(Dictionary<string, string> result, string parentKey)
        {
            if (parentKey.Length > 0 &&
                result.TryGetValue(parentKey, out var existing) &&
                existing.Length == 0)
            {
                result.Remove(parentKey);
            }
        }

        /// <summary>
        /// Calculates the indentation level of a YAML line.
        /// </summary>
        /// <param name="line">The YAML line.</param>
        /// <returns>The indentation level.</returns>
        private static int GetIndentLevel(string line)
        {
            int indent = 0;
            while (indent < line.Length && line[indent] == ' ')
                indent++;
            return indent / 2; // Assume 2 spaces per indent level
        }

        /// <summary>
        /// Builds a full key path from the segments of the frames, skipping the root frame.
        /// </summary>
        /// <param name="frames">The frames on the current path, outermost first, starting with the root.</param>
        /// <returns>The full key path; empty when only the root is present.</returns>
        private static string BuildKey(List<Frame> frames)
        {
            return string.Join(":", frames.Skip(1).Select(f => f.Segment.Replace(":", "\\:")));
        }

        /// <summary>
        /// One step on the path from the root to the current line.
        /// </summary>
        private sealed class Frame
        {
            /// <summary>
            /// Initializes a frame. Mapping keys use <c>2 * indent</c>, list items use <c>2 * indent + 1</c>, and the root uses <c>-1</c>.
            /// </summary>
            /// <param name="depth">The depth used to decide which frames a later line replaces.</param>
            /// <param name="segment">The key or zero-based list index this frame adds to the path.</param>
            public Frame(int depth, string segment)
            {
                Depth = depth;
                Segment = segment;
            }

            /// <summary>
            /// Gets the depth used to decide which frames a later line replaces.
            /// </summary>
            public int Depth { get; }

            /// <summary>
            /// Gets the key or zero-based list index this frame adds to the path.
            /// </summary>
            public string Segment { get; }

            /// <summary>
            /// Gets or sets the index the next list item under this frame receives.
            /// </summary>
            public int NextListIndex { get; set; }

            /// <summary>
            /// Gets the keys already seen directly under this frame, used for duplicate detection.
            /// </summary>
            public HashSet<string> ChildKeys { get; } = new(StringComparer.OrdinalIgnoreCase);
        }
    }
}