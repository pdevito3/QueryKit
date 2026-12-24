namespace QueryKit.Generator;

using Microsoft.CodeAnalysis;

/// <summary>The messages of the analyzer.</summary>
internal static class Diagnostics
{
    public static readonly DiagnosticDescriptor PrivateType = New("QK001", DiagnosticSeverity.Error,
        "QueryKit cannot read a private type",
        "QueryKit cannot filter or sort '{0}', because generated code cannot name it: it is {1}. Make it internal or public.");

    public static readonly DiagnosticDescriptor NoTextConstructor = New("QK002", DiagnosticSeverity.Warning,
        "HasConversion<string> needs a constructor that takes a string",
        "QueryKit cannot make a '{0}' from the text of a filter, so a comparison with a value throws. Give it a public constructor that takes one string and sets each required member.");

    public static readonly DiagnosticDescriptor TooDeep = New("QK003", DiagnosticSeverity.Warning,
        "A generic type nests too deep",
        "'{0}' leads to '{1}', which is more than five generic levels deeper. A path to it throws. Add [assembly: QueryKit.QueryKitType(typeof({1}))] if a filter uses it.");

    public static readonly DiagnosticDescriptor SkippedMember = New("QK004", DiagnosticSeverity.Info,
        "QueryKit skips a member",
        "QueryKit does not serve '{0}', because {1}");

    public static readonly DiagnosticDescriptor UnusableSoundsLike = New("QK005", DiagnosticSeverity.Warning,
        "QueryKit cannot call a SoundsLike method",
        "QueryKit cannot call '{0}.SoundsLike', because the type is {1}. {2}");

    public static readonly DiagnosticDescriptor OldLanguage = New("QK006", DiagnosticSeverity.Error,
        "QueryKit needs C# 11",
        "QueryKit generates code that needs C# 11 or later. Set <LangVersion> to 11 or later, or remove it from the project file.");

    public static readonly DiagnosticDescriptor NoShape = New("QK007", DiagnosticSeverity.Error,
        "QueryKit has no metadata for a type",
        "This call filters or sorts '{0}' in code that another generator made, and the QueryKit generator cannot see such code. {1}");

    public static readonly DiagnosticDescriptor MaybeNoShape = New("QK008", DiagnosticSeverity.Warning,
        "QueryKit can lack the metadata for a type",
        "This use can filter or sort '{0}' in code that another generator made, and the QueryKit generator cannot see such code. {1}");

    public static readonly DiagnosticDescriptor MissingMember = New("QK009", DiagnosticSeverity.Warning,
        "QueryKit does not see a generated member",
        "Another generator makes {0} of '{1}', and the QueryKit generator cannot see it, so a filter does not find it. Declare the member in your own code, for example as a partial property, or move '{1}' to a project that this one references.");

    public static readonly DiagnosticDescriptor MaybePrivateType = New("QK010", DiagnosticSeverity.Info,
        "QueryKit cannot read a private type",
        "Generated code cannot name '{0}', because it is {1}. If it reaches a QueryKit call, the call throws. Make it internal or public.");

    private static DiagnosticDescriptor New(string id, DiagnosticSeverity severity, string title, string message)
        => new(id, title, message, "QueryKit", severity, isEnabledByDefault: true, customTags: WellKnownDiagnosticTags.CompilationEnd);
}
