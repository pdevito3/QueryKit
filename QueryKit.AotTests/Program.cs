using System.Linq.Expressions;
using System.Numerics;
using QueryKit;
using QueryKit.AotTests;
using QueryKit.Generator.Tests;

// Prints the results of the generated metadata. run.sh compares the output of the JIT run with the output of the native run.
Everything<Money>[] rows = [new()];
Values("Own", new Money(1), new Money(0));
Values("Text", "t", "u");
Values("Bool", true, false);
Values("Char", 'b', 'c', 'd');
Values("Size", Size.Large, Size.Small);
Values<sbyte>("SByte", 4, 5, 6);
Values<byte>("Byte", 4, 5, 6);
Values<short>("Short", 4, 5, 6);
Values<ushort>("UShort", 4, 5, 6);
Values("Int", 4, 5, 6);
Values<uint>("UInt", 4, 5, 6);
Values<long>("Long", 4, 5, 6);
Values<ulong>("ULong", 4, 5, 6);
Values<Int128>("Int128", 4, 5, 6);
Values<UInt128>("UInt128", 4, 5, 6);
Values<Half>("Half", (Half)4, (Half)5, (Half)6);
Values<float>("Float", 4, 5, 6);
Values<double>("Double", 4, 5, 6);
Values<decimal>("Decimal", 4, 5, 6);
Values<BigInteger>("Big", 4, 5, 6);
Values("DateTime", new DateTime(2020, 5, 4), new DateTime(2020, 5, 5), new DateTime(2020, 5, 6));
Values("DateTimeOffset", new DateTimeOffset(2020, 5, 4, 0, 0, 0, default), new DateTimeOffset(2020, 5, 5, 0, 0, 0, default));
Values("DateOnly", new DateOnly(2020, 5, 4), new DateOnly(2020, 5, 5), new DateOnly(2020, 5, 6));
Values("TimeOnly", new TimeOnly(4, 0), new TimeOnly(5, 0), new TimeOnly(6, 0));
Values("TimeSpan", TimeSpan.FromHours(4), TimeSpan.FromHours(5), TimeSpan.FromHours(6));
Values("Guid", new Guid(4, 0, 0, new byte[8]), new Guid(5, 0, 0, new byte[8]), new Guid(6, 0, 0, new byte[8]));

Row[] families = [new(), new() { Kids = [], Tags = [], Scores = [] }];
Probe.Filter(families, "First.Name", "==", "a");
Probe.Filter(families, "Kids.Age", ">", 11);
Probe.All(families, "Kids.Age", ">", 2);
Probe.Filter(families, "Kids.Name", "==", "b");
Probe.Filter(families, "Kids.Things.Own", "==", new Money(0));
Probe.Filter(families, "Kids.Things.MaybeDecimal", ">", 4m);
Probe.Filter(families, "Tags", "==", "y");
Probe.Filter(families, "Scores", ">=", 2);
Probe.Filter(families, "Pair.Item2.Amount", "==", 2m);
Probe.Count(families, "Kids");
Probe.Count(families, "Scores");
Probe.Sort(families, "Kids.Count");
Probe.Sort(families, "Tags.Length");
Probe.In(families[0].Kids, "Age", 3, 4);
Probe.In(families[0].Kids, "Name", "b", null);
Probe.Read<Size>("Large");
Probe.Read<DayOfWeek>("Friday");
Probe.Construct<Email>("made");
Probe.SoundsLike(typeof(ShopDb), "abc");
Probe.Operator<Money, Money, Money>(new(1), ExpressionType.Add, new(2));
Probe.Operator<Money, Money, bool>(new(1), ExpressionType.GreaterThan, new(2));
Probe.Operator<Money, Money, bool>(new(1), ExpressionType.Equal, new(1));

var anonymous = new[] { 1, 9 }.Select(i => new { Age = i, Name = "n" + i, Kid = new { Tag = "t" + i } }).ToArray();
Probe.Filter(anonymous, "Age", ">", 5);
Probe.Filter(anonymous, "Kid.Tag", "==", "t9");
Probe.Sort(anonymous, "Age");

return ParserChecks.Run(rows, families) + OperatorChecks.Run() + MemoryChecks.Run() == 0 ? 0 : 1;

void Values<V>(string name, params V[] values)
{
    foreach (var member in (string[])[name, "Maybe" + name])
    {
        if (member != name || name == "Text")
        {
            Probe.Filter(rows, member, "==", null);
            Probe.Filter(rows, member, "!=", null);
        }

        Probe.Sort(rows, member);
        foreach (var value in values)
        {
            foreach (var op in (string[])["==", "!=", ">", "<", ">=", "<="])
            {
                Probe.Filter(rows, member, op, value);
            }
        }
    }
}

// Nothing calls this, so v1 is not in the published app. The generator reads the call and registers the anonymous type.
#pragma warning disable CS8321
static void Discover()
    => new[] { new { Age = 1, Name = "", Kid = new { Tag = "" } } }.ApplyQueryKitFilter("Age == 1");
#pragma warning restore CS8321
