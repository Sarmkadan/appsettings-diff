using BenchmarkDotNet.Running;

namespace AppsettingsDiff.Benchmarks;

/// <summary>Entry point that runs the BenchmarkDotNet benchmarks selected on the command line.</summary>
public static class Program
{
    /// <summary>Runs the benchmarks in this assembly.</summary>
    /// <param name="args">BenchmarkDotNet command-line arguments, for example <c>--filter *TimingSafe*</c>.</param>
    public static void Main(string[] args) =>
        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
}
