using Xunit;
using AppsettingsDiff;

namespace AppsettingsDiff;

public class ConfigDifferValueCaseTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Diff_ShouldReportChanged_WhenStringValueDiffersOnlyInCase(bool caseSensitiveKeys)
    {
        var differ = new ConfigDiffer(new SensitiveKeyDetector());

        var baseline = new FlatConfig();
        baseline.Values["Database:Password"] = "Abc123";

        var target = new FlatConfig();
        target.Values["Database:Password"] = "abc123";

        var result = differ.Diff(baseline, target,
            options: new ConfigDiffOptions { CaseSensitiveKeys = caseSensitiveKeys });

        Assert.Equal(1, result.CountOf(DiffKind.Changed));
        Assert.True(result.HasDifferences);
    }

    [Fact]
    public void Diff_ShouldNotIncrementUnchangedCount_WhenStringValueDiffersOnlyInCase()
    {
        var differ = new ConfigDiffer(new SensitiveKeyDetector());

        var baseline = new FlatConfig();
        baseline.Values["Logging:LogLevel"] = "debug";

        var target = new FlatConfig();
        target.Values["Logging:LogLevel"] = "Debug";

        var result = differ.Diff(baseline, target,
            options: new ConfigDiffOptions { CaseSensitiveKeys = false });

        Assert.Equal(0, result.UnchangedCount);
    }

    [Fact]
    public void Diff_ShouldTreatBooleanValuesAsEqual_WhenCaseDiffers()
    {
        var differ = new ConfigDiffer(new SensitiveKeyDetector());

        var baseline = new FlatConfig();
        baseline.Values["Feature:Enabled"] = "True";

        var target = new FlatConfig();
        target.Values["Feature:Enabled"] = "true";

        var result = differ.Diff(baseline, target,
            options: new ConfigDiffOptions { CaseSensitiveKeys = false });

        Assert.False(result.HasDifferences);
        Assert.Equal(1, result.UnchangedCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Diff_ShouldCountAsUnchanged_WhenValuesAreIdentical(bool caseSensitiveKeys)
    {
        var differ = new ConfigDiffer(new SensitiveKeyDetector());

        var baseline = new FlatConfig();
        baseline.Values["Mode"] = "Production";

        var target = new FlatConfig();
        target.Values["Mode"] = "Production";

        var result = differ.Diff(baseline, target,
            options: new ConfigDiffOptions { CaseSensitiveKeys = caseSensitiveKeys });

        Assert.False(result.HasDifferences);
        Assert.Equal(1, result.UnchangedCount);
    }
}
