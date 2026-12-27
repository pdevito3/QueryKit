namespace QueryKit.Generator;

using System.Text;

/// <summary>Writes the file that registers every shape of the project when its module starts.</summary>
internal static class RegistrationEmitter
{
    public static string Write(Plan plan)
    {
        var text = new StringBuilder(ShapeEmitter.Header);
        foreach (var id in plan.Carriers.Prepend(""))
        {
            text.Append("[assembly: global::QueryKit.Generated.QueryKitCarrier(").Append(ShapeEmitter.Literal(id)).Append(")]\n");
        }

        if (plan.Types.Count + plan.SoundsLike.Count + plan.Sources.Count == 0)
        {
            return text.ToString();
        }

        text.Append($$"""
            namespace QueryKit.Generated
            {
                /// <summary>The QueryKit metadata of this assembly.</summary>
                [global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]
                public static class {{plan.Assembly}}Shapes
                {
                    // The runtime runs this once, and another thread waits until it is done. For a module initializer it does not always wait.
                    static {{plan.Assembly}}Shapes()
                    {

            """);
        foreach (var source in plan.Sources)
        {
            text.Append($"            QueryKitMetadata.AddSource(static () => global::QueryKit.Generated.{source}Shapes.Load());\n");
        }

        text.Append("            QueryKitMetadata.Load(new global::System.Action[]\n            {\n");
        foreach (var type in plan.Types)
        {
            text.Append($"                {plan.Assembly}Members.{type.Id}.Register,\n");
        }

        foreach (var method in plan.SoundsLike)
        {
            var call = $"{method.Context}.SoundsLike(text)";
            text.Append($"                static () => QueryKitMetadata.RegisterSoundsLike<{method.Result}>(typeof({method.Context}), text => {call}, static text => {call}),\n");
        }

        return text.Append($$"""
                        });
                    }

                    /// <summary>Registers the metadata. A second call does nothing.</summary>
                    public static void Load()
                    {
                    }

                    [global::System.Runtime.CompilerServices.ModuleInitializer]
                    internal static void Start() => Load();
                }

                [global::System.Obsolete]
                [global::System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
                internal static partial class {{plan.Assembly}}Members
                {
                }
            }

            """).ToString();
    }
}
