namespace QueryKit.Exceptions;

public sealed class QueryKitTermCountExceededException : QueryKitException
{
    public QueryKitTermCountExceededException(int count, int maxCount)
        : base($"The filter has {count} terms, which exceeds the maximum allowed count of {maxCount}. "
            + "Each name in a property path and each operand of arithmetic is a term. "
            + "To compare one property with many values, use one '^^' with a list in place of many '==' clauses. "
            + "The setting MaxTerms changes the limit.")
    {
    }
}
