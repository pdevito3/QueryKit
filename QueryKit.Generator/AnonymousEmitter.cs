namespace QueryKit.Generator;

using System.Text;

/// <summary>
/// Writes the shape of an anonymous type, or of a type that contains one. C# cannot name an anonymous type, but it gives two
/// objects with the same properties one type. The code makes such an object and passes it to a generic method, so the type
/// parameter <c>A0</c> is the anonymous type.
/// </summary>
internal static class AnonymousEmitter
{
    /// <summary>A type such as <c>List&lt;A0&gt;</c>. Its shape is the usual one, in a generic class.</summary>
    public static void WriteContainer(StringBuilder text, TypeModel type)
    {
        WriteStart(text, type, "");
        text.Append($"            private static void Register{Parameters(type)}({Examples(type)}){Constraints(type)} => Of{Parameters(type)}.Register();\n\n");
        text.Append($"            private static class Of{Parameters(type)}{Constraints(type)}\n            {{\n");
        ShapeEmitter.WriteBody(text, type);
        text.Append("            }\n");
        WriteDefaults(text, type);
    }

    /// <summary>
    /// The anonymous type itself. Only a lambda in the method that made the example can read a property, so each getter calls a delegate.
    /// </summary>
    public static void WriteType(StringBuilder text, TypeModel type)
    {
        var examples = string.Join(", ", type.Anonymous.Select((_, i) => $"a{i}"));
        var members = string.Join(", ", type.Members.Select(member =>
            $"New_{member.Name}({examples}, x => x.{TypeNames.Escape(member.Name)}, x => x.{TypeNames.Escape(member.Name)})"));
        WriteStart(text, type, $", ({examples}) => new MemberShape[] {{ {members} }}");
        text.Append($$"""
                        private static void Register{{Parameters(type)}}({{Examples(type)}}, global::System.Func<{{Arguments(type)}}, MemberShape[]> members){{Constraints(type)}}
                            => QueryKitMetadata.Register<A0>(() => new TypeShape<A0>(members({{examples}})));

            """);
        foreach (var member in type.Members)
        {
            var getter = ShapeEmitter.Getter(member);
            text.Append($$"""

                            private static MemberShape New_{{member.Name}}{{Parameters(type)}}({{Examples(type)}}, global::System.Linq.Expressions.Expression<global::System.Func<A0, {{member.Type}}>> template, global::System.Func<A0, {{member.Type}}> read){{Constraints(type)}}
                            {
                                {{getter}}{{Parameters(type)}}.Read = read;
                                return {{ShapeEmitter.NewMember(type, member, getter + Parameters(type), "() => template")}};
                            }

                            private readonly struct {{getter}}{{Parameters(type)}} : {{ShapeEmitter.GetterInterface(type, member)}}{{Constraints(type)}}
                            {
                                internal static global::System.Func<A0, {{member.Type}}> Read;

                                public static {{ShapeEmitter.GetterResult(type, member)}} Get(object row) => Read(global::System.Runtime.CompilerServices.Unsafe.As<A0>(row));
                            }

                """);
        }

        WriteDefaults(text, type);
    }

    private static void WriteStart(StringBuilder text, TypeModel type, string more)
    {
        text.Append("            internal static void Register()\n            {\n");

        // A type comes after the anonymous types in its own properties.
        var written = new HashSet<int>();
        while (written.Count < type.Anonymous.Count)
        {
            for (var i = 0; i < type.Anonymous.Count; i++)
            {
                var properties = type.Anonymous.Items[i].Properties;
                if (!written.Contains(i) && properties.All(property => property.Uses.All(written.Contains)))
                {
                    var values = properties.Select((property, p) => $"{TypeNames.Escape(property.Name)} = {Example(i, p, property)}");
                    text.Append($"                var a{i} = new {{ {string.Join(", ", values)} }};\n");
                    written.Add(i);
                }
            }
        }

        text.Append($"                Register({string.Join(", ", type.Anonymous.Select((_, i) => $"a{i}"))}{more});\n            }}\n\n");
    }

    private static string Example(int type, int position, AnonymousProperty property)
        => property.Uses.Count == 0 ? $"default({property.Type})"
            : property.Type == $"A{property.Uses.Items[0]}" ? $"a{property.Uses.Items[0]}"
            : $"Default{type}_{position}({string.Join(", ", property.Uses.Select(use => $"a{use}"))})";

    // Gives an example of a property such as List<A1>.
    private static void WriteDefaults(StringBuilder text, TypeModel type)
    {
        for (var i = 0; i < type.Anonymous.Count; i++)
        {
            var position = 0;
            foreach (var property in type.Anonymous.Items[i].Properties)
            {
                if (Example(i, position, property).StartsWith("Default", StringComparison.Ordinal))
                {
                    var parameters = string.Join(", ", property.Uses.Select(use => $"A{use}"));
                    var values = string.Join(", ", property.Uses.Select(use => $"A{use} a{use}"));
                    text.Append($"\n            private static {property.Type} Default{i}_{position}<{parameters}>({values}) => default;\n");
                }

                position++;
            }
        }
    }

    private static string Arguments(TypeModel type) => string.Join(", ", type.Anonymous.Select((_, i) => $"A{i}"));

    private static string Parameters(TypeModel type) => $"<{Arguments(type)}>";

    private static string Examples(TypeModel type) => string.Join(", ", type.Anonymous.Select((_, i) => $"A{i} a{i}"));

    private static string Constraints(TypeModel type) => string.Concat(type.Anonymous.Select((_, i) => $" where A{i} : class"));
}
