namespace QueryKit.Harvest;

using Configuration;
using Exceptions;

/// <summary>
/// Asks the v1 parser only if a text is a filter. Each clause is about a type with no properties and is ignored,
/// so no unknown name and no bad value can hide the answer of the grammar.
/// </summary>
internal static class V1Grammar
{
    private sealed class Nothing;

    public static GrammarAnswer Ask(string text, IQueryKitConfiguration? grammarConfig)
    {
        try
        {
            QueryKit.FilterParser.ParseFilter<Nothing>(text, grammarConfig);
            return GrammarAnswer.Accepts;
        }
        catch (ParsingException e) when (e.Line is not null)
        {
            return GrammarAnswer.Rejects;
        }
        catch (QueryKitNestingDepthExceededException)
        {
            return GrammarAnswer.TooDeep;
        }
        catch (QueryKitInputLengthExceededException)
        {
            return GrammarAnswer.TooLong;
        }
        catch (Exception)
        {
            // v1 builds arithmetic while it reads, so (a + 1) > "x" and (1 + 1) @= 2 stop it before the rest of the text
            return GrammarAnswer.Unknown;
        }
    }

    /// <summary>A configuration with the same operator texts, query names, and limits, that ignores each clause.</summary>
    public static IQueryKitConfiguration ConfigFor(IQueryKitConfiguration? config) => new QueryKitConfiguration(settings =>
    {
        settings.AllowUnknownProperties = true;
        if (config is null)
        {
            return;
        }

        settings.EqualsOperator = config.EqualsOperator;
        settings.NotEqualsOperator = config.NotEqualsOperator;
        settings.GreaterThanOperator = config.GreaterThanOperator;
        settings.LessThanOperator = config.LessThanOperator;
        settings.GreaterThanOrEqualOperator = config.GreaterThanOrEqualOperator;
        settings.LessThanOrEqualOperator = config.LessThanOrEqualOperator;
        settings.ContainsOperator = config.ContainsOperator;
        settings.StartsWithOperator = config.StartsWithOperator;
        settings.EndsWithOperator = config.EndsWithOperator;
        settings.NotContainsOperator = config.NotContainsOperator;
        settings.NotStartsWithOperator = config.NotStartsWithOperator;
        settings.NotEndsWithOperator = config.NotEndsWithOperator;
        settings.InOperator = config.InOperator;
        settings.NotInOperator = config.NotInOperator;
        settings.SoundsLikeOperator = config.SoundsLikeOperator;
        settings.DoesNotSoundLikeOperator = config.DoesNotSoundLikeOperator;
        settings.HasCountEqualToOperator = config.HasCountEqualToOperator;
        settings.HasCountNotEqualToOperator = config.HasCountNotEqualToOperator;
        settings.HasCountGreaterThanOperator = config.HasCountGreaterThanOperator;
        settings.HasCountLessThanOperator = config.HasCountLessThanOperator;
        settings.HasCountGreaterThanOrEqualOperator = config.HasCountGreaterThanOrEqualOperator;
        settings.HasCountLessThanOrEqualOperator = config.HasCountLessThanOrEqualOperator;
        settings.HasOperator = config.HasOperator;
        settings.DoesNotHaveOperator = config.DoesNotHaveOperator;
        settings.CaseInsensitiveAppendix = config.CaseInsensitiveAppendix;
        settings.AndOperator = config.AndOperator;
        settings.OrOperator = config.OrOperator;
        if (config is IQueryKitParseLimits limits)
        {
            settings.MaxInputLength = limits.MaxInputLength;
            settings.MaxNestingDepth = limits.MaxNestingDepth;
        }

        if (config.PropertyMappings is not { } mappings)
        {
            return;
        }

        foreach (var name in mappings.PropertyQueryNames.Concat(mappings.DerivedOrCustomOperationQueryNames))
        {
            settings.CustomOperation<Nothing>((_, _, _) => true).HasQueryName(name).PreventFilter();
        }
    });
}
