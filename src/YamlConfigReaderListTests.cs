using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace AppsettingsDiff
{
    /// <summary>
    /// Tests for list handling in YamlConfigReader: item keys, per-parent indexing and list-of-mapping items.
    /// </summary>
    public class YamlConfigReaderListTests
    {
        /// <summary>
        /// Tests that three scalar items get keys Parent:0..2 and the empty parent placeholder is removed.
        /// </summary>
        [Fact]
        public void Parse_ScalarItems_EmitsIndexedKeysAndRemovesPlaceholder()
        {
            var yaml = "ports:\n  - 80\n  - 443\n  - 8080\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal(3, result.Count);
            Assert.Equal("80", result["ports:0"]);
            Assert.Equal("443", result["ports:1"]);
            Assert.Equal("8080", result["ports:2"]);
            Assert.False(result.ContainsKey("ports"));
        }

        /// <summary>
        /// Tests that two sibling lists each restart their index at zero.
        /// </summary>
        [Fact]
        public void Parse_TwoSiblingLists_IndexEachIndependently()
        {
            var yaml = "first:\n  - a\n  - b\nsecond:\n  - 1\n  - 2\n  - 3\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal(new[] { "first:0", "first:1", "second:0", "second:1", "second:2" }, result.Keys.OrderBy(k => k));
            Assert.Equal("a", result["first:0"]);
            Assert.Equal("b", result["first:1"]);
            Assert.Equal("1", result["second:0"]);
            Assert.Equal("2", result["second:1"]);
            Assert.Equal("3", result["second:2"]);
        }

        /// <summary>
        /// Tests that dashes at the parent's indent and one level deeper produce the same keys.
        /// </summary>
        [Fact]
        public void Parse_ItemsAtSameIndentAndOneLevelDeeper_ProduceSameKeys()
        {
            var yaml = "same:\n- a\n- b\ndeeper:\n  - c\n  - d\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal(new[] { "deeper:0", "deeper:1", "same:0", "same:1" }, result.Keys.OrderBy(k => k));
            Assert.Equal("a", result["same:0"]);
            Assert.Equal("b", result["same:1"]);
            Assert.Equal("c", result["deeper:0"]);
            Assert.Equal("d", result["deeper:1"]);
        }

        /// <summary>
        /// Tests that a list following a nested mapping is keyed under its own parent, not the nested section.
        /// </summary>
        [Fact]
        public void Parse_ListAfterNestedMapping_KeyedUnderOwnParent()
        {
            var yaml = "section:\n  inner:\n    k: v\n  items:\n  - a\n  - b\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal(new[] { "section:inner:k", "section:items:0", "section:items:1" }, result.Keys.OrderBy(k => k));
            Assert.Equal("v", result["section:inner:k"]);
            Assert.Equal("a", result["section:items:0"]);
            Assert.Equal("b", result["section:items:1"]);
        }

        /// <summary>
        /// Tests that quoted items have their quotes stripped and quoted colons are kept as plain text.
        /// </summary>
        [Fact]
        public void Parse_QuotedItems_StripQuotes()
        {
            var yaml = "tags:\n  - \"x y\"\n  - 'z'\n  - \"a: b\"\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal("x y", result["tags:0"]);
            Assert.Equal("z", result["tags:1"]);
            Assert.Equal("a: b", result["tags:2"]);
            Assert.Equal(3, result.Count);
        }

        /// <summary>
        /// Tests that an empty dash item is stored as an empty value at its index.
        /// </summary>
        [Fact]
        public void Parse_EmptyDashItem_StoredAsEmptyValue()
        {
            var yaml = "items:\n  -\n  - b\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal("", result["items:0"]);
            Assert.Equal("b", result["items:1"]);
            Assert.Equal(2, result.Count);
        }

        /// <summary>
        /// Tests that list items of the form "- key: value" with indented keys produce Parent:index:key entries.
        /// </summary>
        [Fact]
        public void Parse_ListOfMappings_ProducesIndexedNestedKeys()
        {
            var yaml = "servers:\n  - name: a\n    port: 1\n  - name: b\n    port: 2\n";

            var result = YamlConfigReader.Parse(yaml);

            Assert.Equal(new[] { "servers:0:name", "servers:0:port", "servers:1:name", "servers:1:port" }, result.Keys.OrderBy(k => k));
            Assert.Equal("a", result["servers:0:name"]);
            Assert.Equal("1", result["servers:0:port"]);
            Assert.Equal("b", result["servers:1:name"]);
            Assert.Equal("2", result["servers:1:port"]);
            Assert.False(result.ContainsKey("servers"));
        }
    }
}
