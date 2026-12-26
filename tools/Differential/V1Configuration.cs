namespace QueryKit.Harvest;

using Configuration;

/// <summary>
/// A configuration with the defaults of 1.18.0 on both sides, so that the comparison shows only the other differences.
/// The tests of the repository cover the new defaults (breaks 64, 65, and 67). A date with no offset keeps its new default (break 66).
/// </summary>
public class V1Configuration(Action<QueryKitSettings> settings) : QueryKitConfiguration(x =>
{
    x.ParameterizeFilterValues = false;
    x.IgnoredClauseBehavior = IgnoredClauseBehavior.ReplaceWithTrue;
    x.MaxInputLength = int.MaxValue;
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
