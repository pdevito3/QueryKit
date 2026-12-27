namespace QueryKit.Configuration;

using System.Linq.Expressions;
using QueryKit.Operators;

public class QueryKitSettings
{
    /// <summary>
    /// The default limit is 100 levels of parentheses. A deeper filter can overflow the stack inside EF Core, which stops
    /// the process. Set <see cref="MaxNestingDepth"/> to change the limit, or to <see cref="int.MaxValue"/> to turn it off.
    /// </summary>
    public const int DefaultMaxNestingDepth = 100;

    /// <summary>
    /// The default limit is 5,000 characters. It limits the work for one filter. <see cref="MaxTerms"/> protects the stack.
    /// Set <see cref="MaxInputLength"/> to change the limit, or to <see cref="int.MaxValue"/> to turn it off.
    /// </summary>
    public const int DefaultMaxInputLength = 5000;

    /// <summary>
    /// The default limit is 100 terms. A term is one name in a property path or one operand of arithmetic, so
    /// <c>Author.Name == "x"</c> has 2 terms. The values in a list do not count. A filter with more terms can overflow the
    /// stack inside EF Core, which stops the process. Set <see cref="MaxTerms"/> to change the limit, or to
    /// <see cref="int.MaxValue"/> to turn it off.
    /// </summary>
    public const int DefaultMaxTerms = 100;

    public QueryKitPropertyMappings PropertyMappings { get; set; } = new QueryKitPropertyMappings();
    public string EqualsOperator { get; set; } = ComparisonOperator.EqualsOperator().Operator();
    public string NotEqualsOperator { get; set; } = ComparisonOperator.NotEqualsOperator().Operator();
    public string GreaterThanOperator { get; set; } = ComparisonOperator.GreaterThanOperator().Operator();
    public string LessThanOperator { get; set; } = ComparisonOperator.LessThanOperator().Operator();
    public string GreaterThanOrEqualOperator { get; set; } = ComparisonOperator.GreaterThanOrEqualOperator().Operator();
    public string LessThanOrEqualOperator { get; set; } = ComparisonOperator.LessThanOrEqualOperator().Operator();
    public string ContainsOperator { get; set; } = ComparisonOperator.ContainsOperator().Operator();
    public string StartsWithOperator { get; set; } = ComparisonOperator.StartsWithOperator().Operator();
    public string EndsWithOperator { get; set; } = ComparisonOperator.EndsWithOperator().Operator();
    public string NotContainsOperator { get; set; } = ComparisonOperator.NotContainsOperator().Operator();
    public string NotStartsWithOperator { get; set; } = ComparisonOperator.NotStartsWithOperator().Operator();
    public string NotEndsWithOperator { get; set; } = ComparisonOperator.NotEndsWithOperator().Operator();
    public string InOperator { get; set; } = ComparisonOperator.InOperator().Operator();
    public string NotInOperator { get; set; } = ComparisonOperator.NotInOperator().Operator();
    public string SoundsLikeOperator { get; set; } = ComparisonOperator.SoundsLikeOperator().Operator();
    public string DoesNotSoundLikeOperator { get; set; } = ComparisonOperator.DoesNotSoundLikeOperator().Operator();
    public string HasCountEqualToOperator { get; set; } = ComparisonOperator.HasCountEqualToOperator().Operator();
    public string HasCountNotEqualToOperator { get; set; } = ComparisonOperator.HasCountNotEqualToOperator().Operator();
    public string HasCountGreaterThanOperator { get; set; } = ComparisonOperator.HasCountGreaterThanOperator().Operator();
    public string HasCountLessThanOperator { get; set; } = ComparisonOperator.HasCountLessThanOperator().Operator();
    public string HasCountGreaterThanOrEqualOperator { get; set; } = ComparisonOperator.HasCountGreaterThanOrEqualOperator().Operator();
    public string HasCountLessThanOrEqualOperator { get; set; } = ComparisonOperator.HasCountLessThanOrEqualOperator().Operator();
    public string HasOperator { get; set; } = ComparisonOperator.HasOperator().Operator();
    public string DoesNotHaveOperator { get; set; } = ComparisonOperator.DoesNotHaveOperator().Operator();
    public string AndOperator { get; set; } = LogicalOperator.AndOperator.Operator();
    public string OrOperator { get; set; } = LogicalOperator.OrOperator.Operator();
    public string CaseInsensitiveAppendix { get; set; } = ComparisonOperator.CaseSensitiveAppendix.ToString();
    public bool AllowUnknownProperties { get; set; }
    public Type? DbContextType { get; set; }
    public int? MaxPropertyDepth { get; set; }
    public int MaxNestingDepth { get; set; } = DefaultMaxNestingDepth;
    public int MaxInputLength { get; set; } = DefaultMaxInputLength;
    public int MaxTerms { get; set; } = DefaultMaxTerms;
    public CaseInsensitiveMode CaseInsensitiveComparison { get; set; } = CaseInsensitiveMode.Lower;

    /// <summary>
    /// When true (the default), filter values are field reads that EF Core sends as SQL parameters. When false,
    /// filter values are constants that EF Core writes into the SQL as literals.
    /// </summary>
    public bool ParameterizeFilterValues { get; set; } = true;

    /// <summary>
    /// The kind of a <see cref="DateTime"/> filter value that has no offset, for example <c>2024-01-15T08:00:00</c>.
    /// The default is <see cref="DateTimeKind.Utc"/>, which Npgsql needs for a <c>timestamp with time zone</c> column.
    /// Use <see cref="DateTimeKind.Unspecified"/> for a <c>timestamp without time zone</c> column. Then a value with
    /// an offset becomes its UTC time. <see cref="DateTimeKind.Local"/> reads the value in the time zone of the server,
    /// also for a <see cref="DateTimeOffset"/>, which is UTC with the other kinds.
    /// </summary>
    public DateTimeKind DateTimeKindForValuesWithoutOffset { get; set; } = DateTimeKind.Utc;

    /// <summary>
    /// What the filter parser does with a clause on a prevented or unknown property. The default is
    /// <see cref="Configuration.IgnoredClauseBehavior.Remove"/>.
    /// </summary>
    public IgnoredClauseBehavior IgnoredClauseBehavior { get; set; } = IgnoredClauseBehavior.Remove;

    /// <summary>
    /// When true, a filter or a sort can use only a property that has a Property mapping, a derived property, or a
    /// custom operation. Any other property is unknown. The default is false.
    /// </summary>
    public bool UseAllowList { get; set; }

    public QueryKitPropertyMapping<TModel> Property<TModel>(Expression<Func<TModel, object>>? propertySelector)
    {
        return PropertyMappings.Property(propertySelector);
    }
    
    public QueryKitPropertyMapping<TModel> DerivedProperty<TModel>(Expression<Func<TModel, object>>? propertySelector)
    {
        return PropertyMappings.DerivedProperty(propertySelector);
    }

    public QueryKitCustomOperationMapping<TModel> CustomOperation<TModel>(Expression<Func<TModel, ComparisonOperator, object, bool>> operationExpression)
    {
        return PropertyMappings.CustomOperation(operationExpression);
    }
}