using System;
using System.IO;
using System.Text;
using Xunit;

namespace AppsettingsDiff
{
    /// <summary>
    /// Tests for the mapping (non-list) behaviour of <see cref="YamlConfigReader"/>: nesting, comments, scalars and errors.
    /// </summary>
    [Collection(ProgramConsoleCollection.Name)]
    public class YamlConfigReaderTests : IDisposable
    {
        private readonly string _tempDir;

        /// <summary>
        /// Creates a per-test temporary directory for files written by ReadFile tests.
        /// </summary>
        public YamlConfigReaderTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "appsettings-diff-yaml-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        /// <summary>
        /// Deletes the temporary directory created for the test.
        /// </summary>
        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        /// <summary>
        /// Tests that nested mappings indented by two spaces per level are flattened to colon-separated paths.
        /// </summary>
        [Fact]
        public void Parse_NestedMappings_FlattensToColonPath()
        {
            var yaml = "A:\n  B:\n    C: value\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal("value", result["A:B:C"]);
            Assert.Single(result);
        }

        /// <summary>
        /// Tests that dedenting by one level places the next key under the correct parent.
        /// </summary>
        [Fact]
        public void Parse_DedentOneLevel_StartsSiblingUnderSameParent()
        {
            var yaml = "A:\n  B:\n    C: 1\n  D: 2\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal("1", result["A:B:C"]);
            Assert.Equal("2", result["A:D"]);
            Assert.False(result.ContainsKey("A:B:D"));
        }

        /// <summary>
        /// Tests that dedenting by two levels places the next key under the root rather than any deeper parent.
        /// </summary>
        [Fact]
        public void Parse_DedentTwoLevels_StartsSiblingAtRoot()
        {
            var yaml = "A:\n  B:\n    C:\n      D: 1\nE: 2\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal("1", result["A:B:C:D"]);
            Assert.Equal("2", result["E"]);
            Assert.False(result.ContainsKey("A:E"));
            Assert.False(result.ContainsKey("E:B"));
        }

        /// <summary>
        /// Tests that a section header with children does not leave an empty entry behind for itself.
        /// </summary>
        [Fact]
        public void Parse_SectionHeaderWithChildren_RemovesEmptySectionEntry()
        {
            var yaml = "Logging:\n  Level: Info\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.False(result.ContainsKey("Logging"));
            Assert.Equal("Info", result["Logging:Level"]);
            Assert.Single(result);
        }

        /// <summary>
        /// Tests that a key with no value and no children is kept as an empty string.
        /// </summary>
        [Fact]
        public void Parse_EmptyLeaf_KeepsEmptyString()
        {
            var yaml = "Name:\nOther: x\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.True(result.ContainsKey("Name"));
            Assert.Equal(string.Empty, result["Name"]);
            Assert.Equal("x", result["Other"]);
        }

        /// <summary>
        /// Tests that full-line comments (including indented ones) and blank lines produce no entries.
        /// </summary>
        [Fact]
        public void Parse_CommentAndBlankLines_AreSkipped()
        {
            var yaml = "# header comment\n\nKey: 1\n   # indented comment\n\n    \nOther: 2\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal(2, result.Count);
            Assert.Equal("1", result["Key"]);
            Assert.Equal("2", result["Other"]);
        }

        /// <summary>
        /// Tests that a trailing inline comment is stripped from an unquoted value.
        /// </summary>
        [Fact]
        public void Parse_TrailingCommentOnUnquotedValue_IsStripped()
        {
            var yaml = "Key: value # note\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal("value", result["Key"]);
        }

        /// <summary>
        /// Tests that a '#' inside double or single quotes is part of the value and is not treated as a comment.
        /// </summary>
        [Fact]
        public void Parse_HashInsideQuotes_IsPreserved()
        {
            var yaml = "Double: \"a # b\"\nSingle: 'c # d'\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal("a # b", result["Double"]);
            Assert.Equal("c # d", result["Single"]);
        }

        /// <summary>
        /// Tests that a quoted value followed by a trailing comment has the quotes removed and the comment dropped.
        /// </summary>
        [Fact]
        public void Parse_QuotedValueWithTrailingComment_RemovesQuotesAndComment()
        {
            var yaml = "Key: \"a\" # note\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal("a", result["Key"]);
        }

        /// <summary>
        /// Tests that a quoted value containing '#' followed by a trailing comment keeps the quoted '#' and drops the comment.
        /// </summary>
        [Fact]
        public void Parse_QuotedHashFollowedByTrailingComment_PreservesHashAndDropsComment()
        {
            var yaml = "Key: \"a # b\" # note\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal("a # b", result["Key"]);
        }

        /// <summary>
        /// Tests that surrounding double or single quotes are removed from scalar values.
        /// </summary>
        [Fact]
        public void Parse_SurroundingQuotes_AreRemoved()
        {
            var yaml = "Double: \"quoted\"\nSingle: 'quoted'\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal("quoted", result["Double"]);
            Assert.Equal("quoted", result["Single"]);
        }

        /// <summary>
        /// Tests that a value containing ':' keeps everything after the first colon.
        /// </summary>
        [Fact]
        public void Parse_ValueWithColons_KeepsEverythingAfterFirstColon()
        {
            var yaml = "Url: http://host:8080/x\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal("http://host:8080/x", result["Url"]);
        }

        /// <summary>
        /// Tests that keys are looked up case-insensitively in the returned dictionary.
        /// </summary>
        [Fact]
        public void Parse_KeyLookup_IsCaseInsensitive()
        {
            var yaml = "Logging:\n  Level: Info\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal("Info", result["logging:level"]);
            Assert.True(result.ContainsKey("LOGGING:LEVEL"));
        }

        /// <summary>
        /// Tests that a duplicate key at the same level keeps the last value and writes a warning to stderr.
        /// </summary>
        [Fact]
        public void Parse_DuplicateKey_KeepsLastValueAndWarns()
        {
            var yaml = "Key: first\nKey: second\n";
            var stderr = new StringWriter();
            var originalErr = Console.Error;
            Console.SetError(stderr);

            try
            {
                var result = YamlConfigReader.Parse(yaml);

                Assert.Equal("second", result["Key"]);
                Assert.Contains("Duplicate key", stderr.ToString());
            }
            finally
            {
                Console.SetError(originalErr);
            }
        }

        /// <summary>
        /// Tests that a non-empty line without a colon throws a FormatException.
        /// </summary>
        [Fact]
        public void Parse_LineWithoutColon_ThrowsFormatException()
        {
            Assert.Throws<FormatException>(() => YamlConfigReader.Parse("just some text\n"));
        }

        /// <summary>
        /// Tests that values starting with an anchor, alias or block scalar indicator throw NotSupportedException.
        /// </summary>
        [Theory]
        [InlineData("Key: &anchor value\n")]
        [InlineData("Key: *alias\n")]
        [InlineData("Key: |\n  text\n")]
        [InlineData("Key: >\n  text\n")]
        public void Parse_AnchorAliasOrBlockScalar_ThrowsNotSupportedException(string yaml)
        {
            Assert.Throws<NotSupportedException>(() => YamlConfigReader.Parse(yaml));
        }

        /// <summary>
        /// Tests that ReadFile wraps an unsupported construct in a FormatException whose message names the file.
        /// </summary>
        [Fact]
        public void ReadFile_UnsupportedConstruct_ThrowsFormatExceptionNamingFile()
        {
            var path = Path.Combine(_tempDir, "anchor.yaml");
            File.WriteAllText(path, "Key: &anchor value\n");

            var ex = Assert.Throws<FormatException>(() => YamlConfigReader.ReadFile(path));

            Assert.Contains(path, ex.Message);
        }

        /// <summary>
        /// Tests that ReadFile throws FileNotFoundException for a path that does not exist.
        /// </summary>
        [Fact]
        public void ReadFile_MissingFile_ThrowsFileNotFoundException()
        {
            var path = Path.Combine(_tempDir, "missing.yaml");

            Assert.Throws<FileNotFoundException>(() => YamlConfigReader.ReadFile(path));
        }

        /// <summary>
        /// Tests that Parse(string) rejects a null argument.
        /// </summary>
        [Fact]
        public void Parse_NullString_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => YamlConfigReader.Parse((string)null!));
        }

        /// <summary>
        /// Tests that Parse(TextReader) rejects a null argument.
        /// </summary>
        [Fact]
        public void Parse_NullReader_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => YamlConfigReader.Parse((TextReader)null!));
        }

        /// <summary>
        /// Tests that a file starting with a UTF-8 byte order mark has its first key parsed without the BOM.
        /// </summary>
        [Fact]
        public void ReadFile_Utf8Bom_FirstKeyParsesCorrectly()
        {
            var path = Path.Combine(_tempDir, "bom.yaml");
            File.WriteAllText(path, "Key: value\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            var result = YamlConfigReader.ReadFile(path);

            Assert.Equal("value", result["Key"]);
        }
    }
}
