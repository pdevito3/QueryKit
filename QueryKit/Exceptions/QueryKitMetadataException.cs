namespace QueryKit.Exceptions;

using System.Text;

/// <summary>
/// Thrown when the QueryKit source generator did not generate the metadata of a type.
/// </summary>
public sealed class QueryKitMetadataException : QueryKitException
{
    public QueryKitMetadataException(Type type) : base(
        $"QueryKit has no metadata for '{SourceName(type)}'. The source generator did not find a QueryKit call that names this type. "
        + $"Add [assembly: QueryKit.QueryKitType(typeof({SourceName(type)}))].")
    {
        Type = type;
    }

    /// <summary>The type that has no metadata.</summary>
    public Type Type { get; }

    // Turns "Shop.Page`1[Shop.Order[]]" into "Shop.Page<Shop.Order[]>".
    private static string SourceName(Type type)
    {
        var name = type.ToString();
        var result = new StringBuilder(name.Length);
        var closings = new Stack<char>();
        for (var i = 0; i < name.Length; i++)
        {
            switch (name[i])
            {
                case '`':
                    while (i + 1 < name.Length && char.IsDigit(name[i + 1]))
                    {
                        i++;
                    }

                    break;
                case '[':
                    var isArray = i + 1 < name.Length && name[i + 1] is ']' or ',';
                    closings.Push(isArray ? ']' : '>');
                    result.Append(isArray ? '[' : '<');
                    break;
                case ']':
                    result.Append(closings.Pop());
                    break;
                case '+':
                    result.Append('.');
                    break;
                default:
                    result.Append(name[i]);
                    break;
            }
        }

        return result.ToString();
    }
}
