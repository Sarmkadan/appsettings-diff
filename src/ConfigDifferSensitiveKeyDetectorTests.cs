using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Xunit;

namespace AppsettingsDiff;

public class ConfigDifferSensitiveKeyDetectorTests
{
    [Theory]
    [InlineData("abc", "abc", true)]
    [InlineData("ABC", "abc", true)]
    [InlineData("abcd", "abc", false)]
    [InlineData("xabc", "abc", false)]
    [InlineData("abcdef", "abc*", true)]
    [InlineData("xabc", "abc*", false)]
    [InlineData("xabc", "*abc", true)]
    [InlineData("abcx", "*abc", false)]
    [InlineData("ab", "*abc", false)]
    [InlineData("xabcy", "*abc*", true)]
    [InlineData("xyz", "*abc*", false)]
    [InlineData("abxc", "a*b*c", true)]
    [InlineData("aXbYc", "a*b*c", true)]
    [InlineData("acb", "a*b*c", false)]
    [InlineData("cba", "a*b*c", false)]
    [InlineData("aba", "ab*ba", false)]
    [InlineData("abba", "ab*ba", true)]
    [InlineData("a", "a*a", false)]
    [InlineData("aa", "a*a", true)]
    [InlineData("a", "*a*a*", false)]
    [InlineData("aaa", "*a*a*", true)]
    [InlineData("", "*", true)]
    [InlineData("abc", "*", true)]
    [InlineData("", "**", true)]
    [InlineData("", "abc", false)]
    [InlineData("", "abc*", false)]
    public void KeyPatternMatcher_IsMatch_ShouldMatchWildcardPatterns(string text, string pattern, bool expected)
    {
        Assert.Equal(expected, KeyPatternMatcher.IsMatch(text, pattern));
    }

    [Fact]
    public void KeyPatternMatcher_IsMatch_ShouldBeOrdinal_WhenOrdinalComparisonRequested()
    {
        Assert.False(KeyPatternMatcher.IsMatch("ABC", "abc", StringComparison.Ordinal));
        Assert.False(KeyPatternMatcher.IsMatch("ABCdef", "abc*", StringComparison.Ordinal));
        Assert.True(KeyPatternMatcher.IsMatch("ABCdef", "abc*", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("ConnectionStrings:Default")]
    [InlineData("Db:Password")]
    [InlineData("Auth:ClientSecret")]
    [InlineData("Jwt:SigningKey")]
    [InlineData("Service:ApiToken")]
    [InlineData("Smtp:Pwd")]
    public void IsSensitive_ShouldFlagKeys_WhenDefaultPatternsApply(string key)
    {
        var detector = new SensitiveKeyDetector();

        Assert.True(detector.IsSensitive(key));
    }

    [Theory]
    [InlineData("Logging:LogLevel:Default")]
    [InlineData("AllowedHosts")]
    [InlineData("Features:Beta")]
    public void IsSensitive_ShouldNotFlagKeys_WhenNoDefaultPatternApplies(string key)
    {
        var detector = new SensitiveKeyDetector();

        Assert.False(detector.IsSensitive(key));
    }

    // Documents current over-matching of the defaults "*key*" and "*api*".
    // Tightening these patterns should be a deliberate change that updates this test.
    [Theory]
    [InlineData("Keycloak:Url")]
    [InlineData("Api:BaseUrl")]
    [InlineData("Monkey:Name")]
    public void IsSensitive_ShouldOverMatch_WhenDefaultKeyAndApiPatternsAreSubstrings(string key)
    {
        var detector = new SensitiveKeyDetector();

        Assert.True(detector.IsSensitive(key));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void IsSensitive_ShouldReturnFalse_WhenKeyIsNullEmptyOrWhitespace(string? key)
    {
        var detector = new SensitiveKeyDetector();

        Assert.False(detector.IsSensitive(key!));
    }

    [Fact]
    public void IsSensitive_ShouldTreatPatternWithoutWildcardAsSubstring()
    {
        var detector = new SensitiveKeyDetector(new[] { "token" });

        Assert.True(detector.IsSensitive("Service:ApiToken"));
        Assert.False(detector.IsSensitive("Service:Name"));
    }

    [Fact]
    public void IsSensitive_ShouldDistinguishCase_WhenCaseSensitiveConstructorUsed()
    {
        var detector = new SensitiveKeyDetector(new[] { "*password*" }, caseSensitive: true);

        Assert.False(detector.IsSensitive("Db:PASSWORD"));
        Assert.True(detector.IsSensitive("Db:password"));
    }

    [Fact]
    public void IsSensitive_ShouldIgnoreCase_WhenCaseSensitiveIsFalse()
    {
        var detector = new SensitiveKeyDetector(new[] { "*password*" }, caseSensitive: false);

        Assert.True(detector.IsSensitive("Db:PASSWORD"));
    }

    [Fact]
    public void IsSensitive_ShouldFlagNothing_WhenPatternListIsNull()
    {
        var detector = new SensitiveKeyDetector((IEnumerable<string>)null!);

        Assert.False(detector.IsSensitive("Db:Password"));
        Assert.False(detector.IsSensitive("Service:ApiToken"));
    }

    [Fact]
    public void IsSensitive_ShouldThrowOperationCanceled_WhenTokenIsCancelled()
    {
        var detector = new SensitiveKeyDetector();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => detector.IsSensitive("Db:Password", cts.Token));
    }

    [Fact]
    public void LoadWithCustomPatterns_ShouldAddTrimmedCustomPatternsToDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sensitive-patterns-{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllLines(path, new[]
            {
                "# internal patterns",
                "",
                "   ",
                "  Internal*Code  ",
                "*tenant*"
            });

            var detector = SensitiveKeyDetector.LoadWithCustomPatterns(path);
            var patterns = detector.GetPatterns();

            Assert.Equal(9 + 2, patterns.Length);
            Assert.Contains("*secret*", patterns);
            Assert.Contains("*pwd*", patterns);
            Assert.Contains("Internal*Code", patterns);
            Assert.Contains("*tenant*", patterns);
            Assert.DoesNotContain("  Internal*Code  ", patterns);
            Assert.DoesNotContain(patterns, p => p.StartsWith('#') || string.IsNullOrWhiteSpace(p));

            Assert.True(detector.IsSensitive("Internal:Legacy:Code"));
            Assert.True(detector.IsSensitive("Db:Password"));
            Assert.True(detector.IsSensitive("Tenant:Name"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void LoadWithCustomPatterns_ShouldThrowArgumentException_WhenPathIsEmptyOrWhitespace(string path)
    {
        Assert.Throws<ArgumentException>(() => SensitiveKeyDetector.LoadWithCustomPatterns(path));
    }

    [Fact]
    public void LoadWithCustomPatterns_ShouldThrowFileNotFound_WhenFileMissing()
    {
        var path = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.txt");

        Assert.Throws<FileNotFoundException>(() => SensitiveKeyDetector.LoadWithCustomPatterns(path));
    }

    [Fact]
    public void ConfigDiffer_ShouldFlagSensitiveAddedKey_WhenCaseSensitiveKeysDisabled()
    {
        var differ = new ConfigDiffer(new SensitiveKeyDetector(), caseSensitiveKeys: false);

        var result = differ.Diff(new FlatConfig(), CreateConfig("Db:PASSWORD", "x"));

        Assert.True(result.Entries.Single(e => e.Key == "Db:PASSWORD").IsSensitive);
    }

    [Fact]
    public void ConfigDiffer_ShouldNotFlagUpperCaseKey_WhenCaseSensitiveKeysEnabled()
    {
        var differ = new ConfigDiffer(new SensitiveKeyDetector(), caseSensitiveKeys: true);

        var result = differ.Diff(new FlatConfig(), CreateConfig("Db:PASSWORD", "x"));

        Assert.False(result.Entries.Single(e => e.Key == "Db:PASSWORD").IsSensitive);
    }

    [Fact]
    public void ConfigDiffer_ShouldFlagLowerCaseKey_WhenCaseSensitiveKeysEnabled()
    {
        var differ = new ConfigDiffer(new SensitiveKeyDetector(), caseSensitiveKeys: true);

        var result = differ.Diff(new FlatConfig(), CreateConfig("Db:password", "x"));

        Assert.True(result.Entries.Single(e => e.Key == "Db:password").IsSensitive);
    }

    private static FlatConfig CreateConfig(string key, string value)
    {
        var config = new FlatConfig();
        config.Values[key] = value;
        return config;
    }
}
