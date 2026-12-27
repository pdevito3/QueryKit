namespace QueryKit.Harvest;

using Configuration;

/// <summary>
/// A configuration that takes back breaks 64, 65, 67, and 69, so that the comparison shows only the other differences.
/// The tests of the repository cover these four defaults.
/// </summary>
public class V1Configuration(Action<QueryKitSettings> settings) : QueryKitConfiguration(x =>
{
    x.ParameterizeFilterValues = false;
    x.IgnoredClauseBehavior = IgnoredClauseBehavior.ReplaceWithTrue;
    x.MaxInputLength = int.MaxValue;
#if WORKING
    x.MaxTerms = int.MaxValue;
#endif
    settings(x);
})
{
#if WORKING
    public static readonly V1Configuration Defaults = new(_ => { });
#else
    public static readonly V1Configuration? Defaults = null;
#endif

    public static IQueryKitConfiguration? Or(IQueryKitConfiguration? config) => config ?? Defaults;
}
