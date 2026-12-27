namespace QueryKit.Configuration;

/// <summary>
/// The limits that the filter parser applies to a filter. A configuration that does not
/// implement this interface uses <see cref="QueryKitSettings.DefaultMaxInputLength"/>,
/// <see cref="QueryKitSettings.DefaultMaxNestingDepth"/>, and <see cref="QueryKitSettings.DefaultMaxTerms"/>.
/// </summary>
public interface IQueryKitParseLimits
{
    int MaxNestingDepth { get; }
    int MaxInputLength { get; }
    int MaxTerms => QueryKitSettings.DefaultMaxTerms;
}
