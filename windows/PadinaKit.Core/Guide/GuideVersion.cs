using System.Globalization;

namespace PadinaKit;

/// <summary>A marketing version, compared numerically with missing parts treated as zero.</summary>
public sealed class GuideVersion : IComparable<GuideVersion>, IEquatable<GuideVersion>
{
    private readonly long[] parts;

    private GuideVersion(long[] parts) => this.parts = parts;

    /// <summary>Parses versions such as v1.2 and 1.2.0-beta.1. An unreleased stamp returns null.</summary>
    public static GuideVersion? Parse(string text)
    {
        var value = text.Trim(' ', '\t', '\u00a0', '\u1680', '\u2000', '\u2001', '\u2002', '\u2003', '\u2004',
            '\u2005', '\u2006', '\u2007', '\u2008', '\u2009', '\u200a', '\u202f', '\u205f', '\u3000');
        if (value.StartsWith('v') || value.StartsWith('V')) value = value[1..];
        var cut = value.AsSpan().IndexOfAny('-', '+');
        if (cut >= 0) value = value[..cut];

        var fields = value.Split('.');
        var numbers = new long[fields.Length];
        for (var i = 0; i < fields.Length; i++)
            if (!long.TryParse(fields[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]) ||
                fields[i].Any(c => c is < '0' or > '9')) return null;

        var count = Array.FindLastIndex(numbers, n => n != 0) + 1;
        return new GuideVersion(numbers[..count]);
    }

    /// <summary>Orders by the first part that differs.</summary>
    public int CompareTo(GuideVersion? other)
    {
        if (other is null) return 1;
        for (var i = 0; i < Math.Min(parts.Length, other.parts.Length); i++)
        {
            var comparison = parts[i].CompareTo(other.parts[i]);
            if (comparison != 0) return comparison;
        }
        return parts.Length.CompareTo(other.parts.Length);
    }

    /// <summary>Compares version numbers, ignoring trailing zeroes.</summary>
    public bool Equals(GuideVersion? other) => other is not null && parts.AsSpan().SequenceEqual(other.parts);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is GuideVersion version && Equals(version);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var part in parts) hash.Add(part);
        return hash.ToHashCode();
    }
}
