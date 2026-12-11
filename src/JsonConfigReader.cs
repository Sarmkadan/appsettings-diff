using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AppsettingsDiff
{
    public class JsonConfigReader
    {
        /// <summary>
        /// Synchronously reads a JSON configuration file and flattens it into a dictionary.
        /// </summary>
        /// <param name="jsonConfigPath">Path to the JSON file.</param>
        /// <returns>A dictionary containing flattened key/value pairs.</returns>
        public Dictionary<string, string> ReadJsonConfig(string jsonConfigPath)
        {
            return ReadJsonConfig(jsonConfigPath, JsonKeyStyle.Dotted);
        }

        /// <summary>
        /// Synchronously reads a JSON configuration file and flattens it into a dictionary using the given key style.
        /// </summary>
        /// <param name="jsonConfigPath">Path to the JSON file.</param>
        /// <param name="style">The key convention to use for nested objects and array elements.</param>
        /// <returns>A dictionary containing flattened key/value pairs.</returns>
        /// <exception cref="FormatException">Thrown when <paramref name="style"/> is <see cref="JsonKeyStyle.AspNet"/> and a property name contains ':'.</exception>
        public Dictionary<string, string> ReadJsonConfig(string jsonConfigPath, JsonKeyStyle style)
        {
            var json = File.ReadAllText(jsonConfigPath);
            using var doc = JsonDocument.Parse(json);
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Flatten(doc.RootElement, string.Empty, values, style);
            return values;
        }

        /// <summary>
        /// Asynchronously reads a JSON configuration file and flattens it into a dictionary.
        /// </summary>
        /// <param name="jsonConfigPath">Path to the JSON file.</param>
        /// <param name="cancellationToken">Token to monitor for cancellation requests.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains a dictionary with flattened key/value pairs.</returns>
        public async Task<Dictionary<string, string>> ReadAsync(string jsonConfigPath, CancellationToken cancellationToken = default)
        {
            return await ReadAsync(jsonConfigPath, JsonKeyStyle.Dotted, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Asynchronously reads a JSON configuration file and flattens it into a dictionary using the given key style.
        /// </summary>
        /// <param name="jsonConfigPath">Path to the JSON file.</param>
        /// <param name="style">The key convention to use for nested objects and array elements.</param>
        /// <param name="cancellationToken">Token to monitor for cancellation requests.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains a dictionary with flattened key/value pairs.</returns>
        /// <exception cref="FormatException">Thrown when <paramref name="style"/> is <see cref="JsonKeyStyle.AspNet"/> and a property name contains ':'. Faults the returned task.</exception>
        public async Task<Dictionary<string, string>> ReadAsync(string jsonConfigPath, JsonKeyStyle style, CancellationToken cancellationToken = default)
        {
            // Open the file as a stream to avoid loading the entire file into memory at once.
            await using var stream = File.OpenRead(jsonConfigPath);

            // Parse the JSON document asynchronously, respecting the cancellation token.
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Flatten(doc.RootElement, string.Empty, values, style);
            return values;
        }

        private static void Flatten(JsonElement element, string prefix, Dictionary<string, string> values, JsonKeyStyle style)
        {
            var separator = style == JsonKeyStyle.AspNet ? ":" : ".";

            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var property in element.EnumerateObject())
                    {
                        if (style == JsonKeyStyle.AspNet && property.Name.Contains(':'))
                        {
                            throw new FormatException($"Property name '{property.Name}' contains ':' and cannot be represented in the AspNet key style.");
                        }

                        var key = string.IsNullOrEmpty(prefix) ? property.Name : $"{prefix}{separator}{property.Name}";
                        Flatten(property.Value, key, values, style);
                    }
                    break;
                case JsonValueKind.Array:
                    int index = 0;
                    foreach (var item in element.EnumerateArray())
                    {
                        var key = style == JsonKeyStyle.AspNet
                            ? (string.IsNullOrEmpty(prefix) ? $"{index}" : $"{prefix}:{index}")
                            : $"{prefix}[{index}]";
                        Flatten(item, key, values, style);
                        index++;
                    }
                    break;
                case JsonValueKind.String:
                    values[prefix] = element.GetString() ?? string.Empty;
                    break;
                case JsonValueKind.Number:
                    values[prefix] = element.GetRawText();
                    break;
                case JsonValueKind.True:
                    values[prefix] = "true";
                    break;
                case JsonValueKind.False:
                    values[prefix] = "false";
                    break;
                case JsonValueKind.Null:
                    values[prefix] = string.Empty;
                    break;
                default:
                    values[prefix] = element.GetRawText();
                    break;
            }
        }
    }
}
