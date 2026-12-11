using Xunit;
using System.Linq;
using AppsettingsDiff;

namespace AppsettingsDiff;

public class ConfigDifferMaxDepthTests
{
    private static DiffResult Run(FlatConfig baseline, FlatConfig target, int? maxDepth, string[]? ignore = null, string? pathPrefix = null)
    {
        var differ = new ConfigDiffer(new SensitiveKeyDetector());
        var options = new ConfigDiffOptions { MaxDepth = maxDepth, PathPrefix = pathPrefix };
        return differ.Diff(baseline, target, ignore, options: options);
    }

    private static FlatConfig Config(params (string Key, string Value)[] pairs)
    {
        var config = new FlatConfig();
        foreach (var (key, value) in pairs)
            config.Values[key] = value;
        return config;
    }

    [Fact]
    public void Diff_CollapsesSeveralDeepChanges_IntoOneChangedEntry()
    {
        var baseline = Config(
            ("Db:Conn:Host", "a"),
            ("Db:Conn:Port", "1"),
            ("Db:Conn:Timeout", "5"));
        var target = Config(
            ("Db:Conn:Host", "b"),
            ("Db:Conn:Port", "2"),
            ("Db:Conn:Timeout", "6"));

        var result = Run(baseline, target, maxDepth: 2);

        var entry = Assert.Single(result.Entries);
        Assert.Equal(DiffKind.Changed, entry.Kind);
        Assert.Equal("Db:Conn", entry.Key);
        Assert.Equal("<3 keys>", entry.OldValue);
        Assert.Equal("<3 keys>", entry.NewValue);
        Assert.Equal(0, result.UnchangedCount);
    }

    [Fact]
    public void Diff_ReportsDeepOnlyAddedSubtree_AsSingleAddedEntry()
    {
        var baseline = Config(("Name", "x"));
        var target = Config(
            ("Name", "x"),
            ("Logging:Console:Level", "Debug"),
            ("Logging:Console:Format", "json"));

        var result = Run(baseline, target, maxDepth: 2);

        var entry = Assert.Single(result.Entries);
        Assert.Equal(DiffKind.Added, entry.Kind);
        Assert.Equal("Logging:Console", entry.Key);
        Assert.Null(entry.OldValue);
        Assert.Equal("<2 keys>", entry.NewValue);
        Assert.Equal(1, result.UnchangedCount);
    }

    [Fact]
    public void Diff_ReportsDeepOnlyRemovedSubtree_AsSingleRemovedEntry()
    {
        var baseline = Config(
            ("Cache:Redis:Host", "r"),
            ("Cache:Redis:Db", "0"));
        var target = Config();

        var result = Run(baseline, target, maxDepth: 2);

        var entry = Assert.Single(result.Entries);
        Assert.Equal(DiffKind.Removed, entry.Kind);
        Assert.Equal("Cache:Redis", entry.Key);
        Assert.Equal("<2 keys>", entry.OldValue);
        Assert.Null(entry.NewValue);
    }

    [Fact]
    public void Diff_IdenticalSubtrees_ProduceNoEntriesAndCountOnce()
    {
        var baseline = Config(
            ("A:B:C", "1"),
            ("A:B:D", "2"),
            ("A:B:E", "3"));
        var target = Config(
            ("A:B:C", "1"),
            ("A:B:D", "2"),
            ("A:B:E", "3"));

        var result = Run(baseline, target, maxDepth: 2);

        Assert.False(result.HasDifferences);
        Assert.Equal(1, result.UnchangedCount);
    }

    [Fact]
    public void Diff_MixesShallowAndDeepKeys()
    {
        var baseline = Config(
            ("Name", "old"),
            ("Same", "1"),
            ("Svc:Retry:Count", "3"),
            ("Svc:Retry:Delay", "10"));
        var target = Config(
            ("Name", "new"),
            ("Same", "1"),
            ("Svc:Retry:Count", "4"),
            ("Svc:Retry:Delay", "10"));

        var result = Run(baseline, target, maxDepth: 2);

        Assert.Equal(2, result.Entries.Count);
        var shallow = Assert.Single(result.Entries, e => e.Key == "Name");
        Assert.Equal(DiffKind.Changed, shallow.Kind);
        Assert.Equal("old", shallow.OldValue);
        Assert.Equal("new", shallow.NewValue);

        var deep = Assert.Single(result.Entries, e => e.Key == "Svc:Retry");
        Assert.Equal(DiffKind.Changed, deep.Kind);
        Assert.Equal(1, result.UnchangedCount);
    }

    [Fact]
    public void Diff_PropagatesSensitivity_FromAnyDescendantKey()
    {
        var baseline = Config(
            ("Db:Conn:Host", "h"),
            ("Db:Conn:Password", "hunter2"));
        var target = Config(
            ("Db:Conn:Host", "h"),
            ("Db:Conn:Password", "hunter3"));

        var result = Run(baseline, target, maxDepth: 2);

        var entry = Assert.Single(result.Entries);
        Assert.Equal("Db:Conn", entry.Key);
        Assert.True(entry.IsSensitive);
        Assert.DoesNotContain("hunter", entry.OldValue);
        Assert.DoesNotContain("hunter", entry.NewValue);
    }

    [Fact]
    public void Diff_NonSensitiveSubtree_IsNotFlaggedSensitive()
    {
        var baseline = Config(("Db:Conn:Host", "a"));
        var target = Config(("Db:Conn:Host", "b"));

        var result = Run(baseline, target, maxDepth: 2);

        var entry = Assert.Single(result.Entries);
        Assert.False(entry.IsSensitive);
    }

    [Fact]
    public void Diff_TreatsDotSeparatedKeysAsSegments()
    {
        var baseline = Config(
            ("Db.Conn.Host", "a"),
            ("Db.Conn.Port", "1"));
        var target = Config(
            ("Db.Conn.Host", "b"),
            ("Db.Conn.Port", "2"));

        var result = Run(baseline, target, maxDepth: 2);

        var entry = Assert.Single(result.Entries);
        Assert.Equal(DiffKind.Changed, entry.Kind);
        Assert.Equal("Db.Conn", entry.Key);
    }

    [Fact]
    public void Diff_CountsArrayIndexAsALevel()
    {
        var baseline = Config(
            ("Items[0].Name", "a"),
            ("Items[1].Name", "b"));
        var target = Config(
            ("Items[0].Name", "x"),
            ("Items[1].Name", "y"));

        var result = Run(baseline, target, maxDepth: 2);

        Assert.Equal(2, result.Entries.Count);
        Assert.Contains(result.Entries, e => e.Key == "Items[0]" && e.Kind == DiffKind.Changed);
        Assert.Contains(result.Entries, e => e.Key == "Items[1]" && e.Kind == DiffKind.Changed);
    }

    [Fact]
    public void Diff_ArrayIndexBeyondLimit_CollapsesToArrayKey()
    {
        var baseline = Config(("Items[0].Name", "a"));
        var target = Config(("Items[0].Name", "b"));

        var result = Run(baseline, target, maxDepth: 1);

        var entry = Assert.Single(result.Entries);
        Assert.Equal("Items", entry.Key);
    }

    [Fact]
    public void Diff_MaxDepthZeroAndNull_BehaveAsUnlimited()
    {
        var baseline = Config(
            ("Db:Conn:Host", "a"),
            ("Db:Conn:Port", "1"),
            ("Name", "x"));
        var target = Config(
            ("Db:Conn:Host", "b"),
            ("Db:Conn:Port", "2"),
            ("Name", "x"));

        var unlimited = Run(baseline, target, maxDepth: null);
        var zero = Run(baseline, target, maxDepth: 0);

        Assert.Equal(2, unlimited.Entries.Count);
        Assert.All(unlimited.Entries, e => Assert.Equal(DiffKind.Changed, e.Kind));
        Assert.Equal(
            unlimited.Entries.Select(e => (e.Kind, e.Key, e.OldValue, e.NewValue)),
            zero.Entries.Select(e => (e.Kind, e.Key, e.OldValue, e.NewValue)));
        Assert.Equal(unlimited.UnchangedCount, zero.UnchangedCount);
    }

    [Fact]
    public void Diff_AppliesIgnorePatternsToFullKeysBeforeCollapsing()
    {
        var baseline = Config(
            ("Svc:Retry:Timeout", "5"),
            ("Svc:Retry:Count", "3"));
        var target = Config(
            ("Svc:Retry:Timeout", "9"),
            ("Svc:Retry:Count", "3"));

        var result = Run(baseline, target, maxDepth: 2, ignore: new[] { "*:Timeout" });

        Assert.False(result.HasDifferences);
        Assert.Equal(2, result.IgnoredCount);
    }

    [Fact]
    public void Diff_AppliesPathPrefixToFullKeysBeforeCollapsing()
    {
        var baseline = Config(
            ("Svc:Retry:Count", "3"),
            ("Other:Retry:Count", "3"));
        var target = Config(
            ("Svc:Retry:Count", "4"),
            ("Other:Retry:Count", "4"));

        var result = Run(baseline, target, maxDepth: 2, pathPrefix: "Svc");

        var entry = Assert.Single(result.Entries);
        Assert.Equal("Svc:Retry", entry.Key);
    }
}
