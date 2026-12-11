using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace AppsettingsDiff
{
    /// <summary>
    /// Tests for the opt-in <see cref="JsonKeyStyle"/> conventions of <see cref="JsonConfigReader"/>.
    /// </summary>
    public class JsonConfigReaderKeyStyleTests
    {
        private static string WriteTempJson(string json)
        {
            var path = Path.GetTempFileName();
            File.WriteAllText(path, json);
            return path;
        }

        [Fact]
        public void AspNet_NestedObjects_JoinWithColon()
        {
            var path = WriteTempJson(@"{ ""Logging"": { ""LogLevel"": { ""Default"": ""Information"" } } }");
            try
            {
                var config = new JsonConfigReader().ReadJsonConfig(path, JsonKeyStyle.AspNet);

                Assert.Equal("Information", config["Logging:LogLevel:Default"]);
                Assert.DoesNotContain("Logging.LogLevel.Default", config.Keys);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void AspNet_ArrayOfScalars_UsesIndexSegments()
        {
            var path = WriteTempJson(@"{ ""Hosts"": [ ""a.example"", ""b.example"" ] }");
            try
            {
                var config = new JsonConfigReader().ReadJsonConfig(path, JsonKeyStyle.AspNet);

                Assert.Equal("a.example", config["Hosts:0"]);
                Assert.Equal("b.example", config["Hosts:1"]);
                Assert.Equal(2, config.Count);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void AspNet_ArrayOfObjects_UsesIndexThenMemberSegments()
        {
            var path = WriteTempJson(@"{ ""Items"": [ { ""Name"": ""x"" }, { ""Name"": ""y"" } ] }");
            try
            {
                var config = new JsonConfigReader().ReadJsonConfig(path, JsonKeyStyle.AspNet);

                Assert.Equal("x", config["Items:0:Name"]);
                Assert.Equal("y", config["Items:1:Name"]);
                Assert.Equal(2, config.Count);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void AspNet_NestedArrays_UseIndexSegmentsAtEachLevel()
        {
            var path = WriteTempJson(@"{ ""Matrix"": [ [ 1, 2 ], [ 3 ] ] }");
            try
            {
                var config = new JsonConfigReader().ReadJsonConfig(path, JsonKeyStyle.AspNet);

                Assert.Equal("1", config["Matrix:0:0"]);
                Assert.Equal("2", config["Matrix:0:1"]);
                Assert.Equal("3", config["Matrix:1:0"]);
                Assert.Equal(3, config.Count);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void AspNet_PropertyNameContainingColon_ThrowsFormatExceptionNamingProperty()
        {
            var path = WriteTempJson(@"{ ""Section"": { ""bad:name"": ""value"" } }");
            try
            {
                var ex = Assert.Throws<FormatException>(() => new JsonConfigReader().ReadJsonConfig(path, JsonKeyStyle.AspNet));

                Assert.Contains("bad:name", ex.Message);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void DefaultStyle_IsDotted_AndOverloadsMatchExplicitDotted()
        {
            var path = WriteTempJson(@"{ ""Logging"": { ""LogLevel"": { ""Default"": ""Information"" } }, ""Items"": [ { ""Name"": ""x"" } ] }");
            try
            {
                var reader = new JsonConfigReader();

                var implicitDotted = reader.ReadJsonConfig(path);
                var explicitDotted = reader.ReadJsonConfig(path, JsonKeyStyle.Dotted);

                Assert.Equal("Information", implicitDotted["Logging.LogLevel.Default"]);
                Assert.Equal("x", implicitDotted["Items[0].Name"]);
                Assert.Equal(explicitDotted.Count, implicitDotted.Count);
                foreach (var kvp in explicitDotted)
                {
                    Assert.Equal(kvp.Value, implicitDotted[kvp.Key]);
                }
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public async Task ReadAsync_AspNet_ProducesColonKeys()
        {
            var path = WriteTempJson(@"{ ""Logging"": { ""LogLevel"": { ""Default"": ""Information"" } }, ""Items"": [ { ""Name"": ""x"" } ] }");
            try
            {
                var config = await new JsonConfigReader().ReadAsync(path, JsonKeyStyle.AspNet);

                Assert.Equal("Information", config["Logging:LogLevel:Default"]);
                Assert.Equal("x", config["Items:0:Name"]);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void AspNetStyle_EnvOverlay_ReplacesExistingKey_AndJsonPatchPathIsSegmented()
        {
            var path = WriteTempJson(@"{ ""Features"": { ""Beta"": ""false"" }, ""Logging"": { ""LogLevel"": { ""Default"": ""Information"" } } }");
            try
            {
                var config = new JsonConfigReader().ReadJsonConfig(path, JsonKeyStyle.AspNet);
                var envVars = new Dictionary<string, string> { ["Features__Beta"] = "true" };

                var result = EnvVarOverlay.Apply(config, envVars, out var overriddenKeys);

                Assert.Contains("Features:Beta", overriddenKeys);
                Assert.Equal("true", result["Features:Beta"]);
                Assert.Equal("/Logging/LogLevel/Default", JsonPatchOperation.FromConfigKey("Logging:LogLevel:Default"));
                Assert.True(config.ContainsKey("Logging:LogLevel:Default"));
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
