namespace QueryKit.Binding;

using Operators;

/// <summary>Makes the output of a filter: a tree for a database, or steps for rows in memory.</summary>
internal interface IFilterBuilder<TClause>
{
    TClause Compare(in BoundComparison comparison);

    /// <param name="op">The comparison.</param>
    /// <param name="terms">The left side and then the right side, each in postfix order.</param>
    /// <param name="dbContextType">For the phonetic operators.</param>
    TClause CompareArithmetic(ComparisonOperator op, List<BoundTerm> terms, Type? dbContextType);

    TClause CustomOperation(QueryKitPropertyInfo operation, ComparisonOperator op, object? value);

    /// <summary>A clause on a property that cannot be filtered.</summary>
    TClause Ignored();

    /// <summary>A clause that matches every row.</summary>
    TClause True();

    TClause Join(bool and, TClause left, TClause right);
}
