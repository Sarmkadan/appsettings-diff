using System.Security.Cryptography;
using System.Text;
using BenchmarkDotNet.Attributes;

namespace AppsettingsDiff.Benchmarks;

/// <summary>
/// Compares <see cref="TimingSafeComparer.FixedTimeEquals(string?, string?)"/> with <see cref="string.Equals(string?, string?)"/>
/// and <see cref="CryptographicOperations.FixedTimeEquals(ReadOnlySpan{byte}, ReadOnlySpan{byte})"/> on equal inputs of 16, 256 and 4096 bytes.
/// </summary>
/// <remarks>
/// Inputs are ASCII, so the UTF-8 byte length equals the string length. The two operands are distinct instances with equal
/// content, so <c>string.Equals</c> cannot short-circuit on reference equality. The byte baseline encodes in <c>GlobalSetup</c>,
/// which means its timing excludes the UTF-8 encoding that <see cref="TimingSafeComparer.FixedTimeEquals(string?, string?)"/> performs.
/// </remarks>
[MemoryDiagnoser]
public class TimingSafeComparerBenchmarks
{
    private string _left = string.Empty;
    private string _right = string.Empty;
    private byte[] _leftBytes = [];
    private byte[] _rightBytes = [];

    /// <summary>Length of each operand in bytes (and characters, since inputs are ASCII).</summary>
    [Params(16, 256, 4096)]
    public int Length { get; set; }

    /// <summary>Builds two equal-content operands and their pre-encoded UTF-8 forms.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var chars = new char[Length];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = (char)('a' + (i % 26));
        }

        _left = new string(chars);
        _right = new string(chars);
        _leftBytes = Encoding.UTF8.GetBytes(_left);
        _rightBytes = Encoding.UTF8.GetBytes(_right);
    }

    /// <summary>Baseline: ordinal <c>string.Equals</c>, which is not constant-time.</summary>
    [Benchmark(Baseline = true)]
    public bool StringEquals() => string.Equals(_left, _right);

    /// <summary>Timing-safe string comparison including UTF-8 encoding of both operands.</summary>
    [Benchmark]
    public bool TimingSafeComparer_FixedTimeEquals_String() => TimingSafeComparer.FixedTimeEquals(_left, _right);

    /// <summary>Constant-time comparison of already-encoded UTF-8 bytes; excludes encoding cost.</summary>
    [Benchmark]
    public bool CryptographicOperations_FixedTimeEquals_Bytes() =>
        CryptographicOperations.FixedTimeEquals(_leftBytes, _rightBytes);
}
