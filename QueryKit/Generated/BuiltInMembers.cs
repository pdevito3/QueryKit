namespace QueryKit.Generated;

using System.Linq.Expressions;
using System.Numerics;
using System.Runtime.CompilerServices;

// The members of the types that every app can use without generated code.
internal static class BuiltInMembers
{
    public static MemberShape[] OfString() =>
    [
        new ValueMember<string, int, Numbers<int>, GetStringLength>("Length", static () => x => x.Length)
    ];

    public static MemberShape[] OfDecimal() =>
    [
        Of<decimal, byte, Numbers<byte>, GetDecimalScale>("Scale", static () => x => x.Scale)
    ];

    public static MemberShape[] OfBigInteger() =>
    [
        Of<BigInteger, bool, EqualOnly<bool>, GetBigIntegerIsPowerOfTwo>("IsPowerOfTwo", static () => x => x.IsPowerOfTwo),
        Of<BigInteger, bool, EqualOnly<bool>, GetBigIntegerIsZero>("IsZero", static () => x => x.IsZero),
        Of<BigInteger, bool, EqualOnly<bool>, GetBigIntegerIsOne>("IsOne", static () => x => x.IsOne),
        Of<BigInteger, bool, EqualOnly<bool>, GetBigIntegerIsEven>("IsEven", static () => x => x.IsEven),
        Of<BigInteger, int, Numbers<int>, GetBigIntegerSign>("Sign", static () => x => x.Sign)
    ];

    public static MemberShape[] OfDateTime() =>
    [
        Of<DateTime, DateTime, Ordered<DateTime>, GetDateTimeDate>("Date", static () => x => x.Date),
        Of<DateTime, int, Numbers<int>, GetDateTimeDay>("Day", static () => x => x.Day),
        Of<DateTime, DayOfWeek, EqualOnly<DayOfWeek>, GetDateTimeDayOfWeek>("DayOfWeek", static () => x => x.DayOfWeek),
        Of<DateTime, int, Numbers<int>, GetDateTimeDayOfYear>("DayOfYear", static () => x => x.DayOfYear),
        Of<DateTime, int, Numbers<int>, GetDateTimeHour>("Hour", static () => x => x.Hour),
        Of<DateTime, DateTimeKind, EqualOnly<DateTimeKind>, GetDateTimeKind>("Kind", static () => x => x.Kind),
        Of<DateTime, int, Numbers<int>, GetDateTimeMillisecond>("Millisecond", static () => x => x.Millisecond),
        Of<DateTime, int, Numbers<int>, GetDateTimeMicrosecond>("Microsecond", static () => x => x.Microsecond),
        Of<DateTime, int, Numbers<int>, GetDateTimeNanosecond>("Nanosecond", static () => x => x.Nanosecond),
        Of<DateTime, int, Numbers<int>, GetDateTimeMinute>("Minute", static () => x => x.Minute),
        Of<DateTime, int, Numbers<int>, GetDateTimeMonth>("Month", static () => x => x.Month),
        Of<DateTime, int, Numbers<int>, GetDateTimeSecond>("Second", static () => x => x.Second),
        Of<DateTime, long, Numbers<long>, GetDateTimeTicks>("Ticks", static () => x => x.Ticks),
        Of<DateTime, TimeSpan, Ordered<TimeSpan>, GetDateTimeTimeOfDay>("TimeOfDay", static () => x => x.TimeOfDay),
        Of<DateTime, int, Numbers<int>, GetDateTimeYear>("Year", static () => x => x.Year)
    ];

    public static MemberShape[] OfDateTimeOffset() =>
    [
        Of<DateTimeOffset, DateTime, Ordered<DateTime>, GetDateTimeOffsetDateTime>("DateTime", static () => x => x.DateTime),
        Of<DateTimeOffset, DateTime, Ordered<DateTime>, GetDateTimeOffsetUtcDateTime>("UtcDateTime", static () => x => x.UtcDateTime),
        Of<DateTimeOffset, DateTime, Ordered<DateTime>, GetDateTimeOffsetLocalDateTime>("LocalDateTime", static () => x => x.LocalDateTime),
        Of<DateTimeOffset, DateTime, Ordered<DateTime>, GetDateTimeOffsetDate>("Date", static () => x => x.Date),
        Of<DateTimeOffset, int, Numbers<int>, GetDateTimeOffsetDay>("Day", static () => x => x.Day),
        Of<DateTimeOffset, DayOfWeek, EqualOnly<DayOfWeek>, GetDateTimeOffsetDayOfWeek>("DayOfWeek", static () => x => x.DayOfWeek),
        Of<DateTimeOffset, int, Numbers<int>, GetDateTimeOffsetDayOfYear>("DayOfYear", static () => x => x.DayOfYear),
        Of<DateTimeOffset, int, Numbers<int>, GetDateTimeOffsetHour>("Hour", static () => x => x.Hour),
        Of<DateTimeOffset, int, Numbers<int>, GetDateTimeOffsetMillisecond>("Millisecond", static () => x => x.Millisecond),
        Of<DateTimeOffset, int, Numbers<int>, GetDateTimeOffsetMicrosecond>("Microsecond", static () => x => x.Microsecond),
        Of<DateTimeOffset, int, Numbers<int>, GetDateTimeOffsetNanosecond>("Nanosecond", static () => x => x.Nanosecond),
        Of<DateTimeOffset, int, Numbers<int>, GetDateTimeOffsetMinute>("Minute", static () => x => x.Minute),
        Of<DateTimeOffset, int, Numbers<int>, GetDateTimeOffsetMonth>("Month", static () => x => x.Month),
        Of<DateTimeOffset, TimeSpan, Ordered<TimeSpan>, GetDateTimeOffsetOffset>("Offset", static () => x => x.Offset),
        Of<DateTimeOffset, int, Numbers<int>, GetDateTimeOffsetTotalOffsetMinutes>("TotalOffsetMinutes", static () => x => x.TotalOffsetMinutes),
        Of<DateTimeOffset, int, Numbers<int>, GetDateTimeOffsetSecond>("Second", static () => x => x.Second),
        Of<DateTimeOffset, long, Numbers<long>, GetDateTimeOffsetTicks>("Ticks", static () => x => x.Ticks),
        Of<DateTimeOffset, long, Numbers<long>, GetDateTimeOffsetUtcTicks>("UtcTicks", static () => x => x.UtcTicks),
        Of<DateTimeOffset, TimeSpan, Ordered<TimeSpan>, GetDateTimeOffsetTimeOfDay>("TimeOfDay", static () => x => x.TimeOfDay),
        Of<DateTimeOffset, int, Numbers<int>, GetDateTimeOffsetYear>("Year", static () => x => x.Year)
    ];

    public static MemberShape[] OfDateOnly() =>
    [
        Of<DateOnly, int, Numbers<int>, GetDateOnlyYear>("Year", static () => x => x.Year),
        Of<DateOnly, int, Numbers<int>, GetDateOnlyMonth>("Month", static () => x => x.Month),
        Of<DateOnly, int, Numbers<int>, GetDateOnlyDay>("Day", static () => x => x.Day),
        Of<DateOnly, DayOfWeek, EqualOnly<DayOfWeek>, GetDateOnlyDayOfWeek>("DayOfWeek", static () => x => x.DayOfWeek),
        Of<DateOnly, int, Numbers<int>, GetDateOnlyDayOfYear>("DayOfYear", static () => x => x.DayOfYear),
        Of<DateOnly, int, Numbers<int>, GetDateOnlyDayNumber>("DayNumber", static () => x => x.DayNumber)
    ];

    public static MemberShape[] OfTimeOnly() =>
    [
        Of<TimeOnly, int, Numbers<int>, GetTimeOnlyHour>("Hour", static () => x => x.Hour),
        Of<TimeOnly, int, Numbers<int>, GetTimeOnlyMinute>("Minute", static () => x => x.Minute),
        Of<TimeOnly, int, Numbers<int>, GetTimeOnlySecond>("Second", static () => x => x.Second),
        Of<TimeOnly, int, Numbers<int>, GetTimeOnlyMillisecond>("Millisecond", static () => x => x.Millisecond),
        Of<TimeOnly, int, Numbers<int>, GetTimeOnlyMicrosecond>("Microsecond", static () => x => x.Microsecond),
        Of<TimeOnly, int, Numbers<int>, GetTimeOnlyNanosecond>("Nanosecond", static () => x => x.Nanosecond),
        Of<TimeOnly, long, Numbers<long>, GetTimeOnlyTicks>("Ticks", static () => x => x.Ticks)
    ];

    public static MemberShape[] OfTimeSpan() =>
    [
        Of<TimeSpan, long, Numbers<long>, GetTimeSpanTicks>("Ticks", static () => x => x.Ticks),
        Of<TimeSpan, int, Numbers<int>, GetTimeSpanDays>("Days", static () => x => x.Days),
        Of<TimeSpan, int, Numbers<int>, GetTimeSpanHours>("Hours", static () => x => x.Hours),
        Of<TimeSpan, int, Numbers<int>, GetTimeSpanMilliseconds>("Milliseconds", static () => x => x.Milliseconds),
        Of<TimeSpan, int, Numbers<int>, GetTimeSpanMicroseconds>("Microseconds", static () => x => x.Microseconds),
        Of<TimeSpan, int, Numbers<int>, GetTimeSpanNanoseconds>("Nanoseconds", static () => x => x.Nanoseconds),
        Of<TimeSpan, int, Numbers<int>, GetTimeSpanMinutes>("Minutes", static () => x => x.Minutes),
        Of<TimeSpan, int, Numbers<int>, GetTimeSpanSeconds>("Seconds", static () => x => x.Seconds),
        Of<TimeSpan, double, Numbers<double>, GetTimeSpanTotalDays>("TotalDays", static () => x => x.TotalDays),
        Of<TimeSpan, double, Numbers<double>, GetTimeSpanTotalHours>("TotalHours", static () => x => x.TotalHours),
        Of<TimeSpan, double, Numbers<double>, GetTimeSpanTotalMilliseconds>("TotalMilliseconds", static () => x => x.TotalMilliseconds),
        Of<TimeSpan, double, Numbers<double>, GetTimeSpanTotalMicroseconds>("TotalMicroseconds", static () => x => x.TotalMicroseconds),
        Of<TimeSpan, double, Numbers<double>, GetTimeSpanTotalNanoseconds>("TotalNanoseconds", static () => x => x.TotalNanoseconds),
        Of<TimeSpan, double, Numbers<double>, GetTimeSpanTotalMinutes>("TotalMinutes", static () => x => x.TotalMinutes),
        Of<TimeSpan, double, Numbers<double>, GetTimeSpanTotalSeconds>("TotalSeconds", static () => x => x.TotalSeconds)
    ];

    public static MemberShape[] OfGuid() =>
    [
        Of<Guid, int, Numbers<int>, GetGuidVariant>("Variant", static () => x => x.Variant),
        Of<Guid, int, Numbers<int>, GetGuidVersion>("Version", static () => x => x.Version)
    ];

    private static InnerMember<TOwner, V, TKind, TGet> Of<TOwner, V, TKind, TGet>(string name, Func<Expression<Func<TOwner, V>>> template)
        where V : struct where TKind : struct, IValueKind<V> where TGet : struct, IInnerGet<TOwner, V>
        => new(name, template);

    private readonly struct GetStringLength : IValueGet<int> { public static int Get(object row) => Unsafe.As<string>(row).Length; }

    private readonly struct GetDecimalScale : IInnerGet<decimal, byte> { public static byte Get(in decimal x) => x.Scale; }

    private readonly struct GetBigIntegerIsPowerOfTwo : IInnerGet<BigInteger, bool> { public static bool Get(in BigInteger x) => x.IsPowerOfTwo; }
    private readonly struct GetBigIntegerIsZero : IInnerGet<BigInteger, bool> { public static bool Get(in BigInteger x) => x.IsZero; }
    private readonly struct GetBigIntegerIsOne : IInnerGet<BigInteger, bool> { public static bool Get(in BigInteger x) => x.IsOne; }
    private readonly struct GetBigIntegerIsEven : IInnerGet<BigInteger, bool> { public static bool Get(in BigInteger x) => x.IsEven; }
    private readonly struct GetBigIntegerSign : IInnerGet<BigInteger, int> { public static int Get(in BigInteger x) => x.Sign; }

    private readonly struct GetDateTimeDate : IInnerGet<DateTime, DateTime> { public static DateTime Get(in DateTime x) => x.Date; }
    private readonly struct GetDateTimeDay : IInnerGet<DateTime, int> { public static int Get(in DateTime x) => x.Day; }
    private readonly struct GetDateTimeDayOfWeek : IInnerGet<DateTime, DayOfWeek> { public static DayOfWeek Get(in DateTime x) => x.DayOfWeek; }
    private readonly struct GetDateTimeDayOfYear : IInnerGet<DateTime, int> { public static int Get(in DateTime x) => x.DayOfYear; }
    private readonly struct GetDateTimeHour : IInnerGet<DateTime, int> { public static int Get(in DateTime x) => x.Hour; }
    private readonly struct GetDateTimeKind : IInnerGet<DateTime, DateTimeKind> { public static DateTimeKind Get(in DateTime x) => x.Kind; }
    private readonly struct GetDateTimeMillisecond : IInnerGet<DateTime, int> { public static int Get(in DateTime x) => x.Millisecond; }
    private readonly struct GetDateTimeMicrosecond : IInnerGet<DateTime, int> { public static int Get(in DateTime x) => x.Microsecond; }
    private readonly struct GetDateTimeNanosecond : IInnerGet<DateTime, int> { public static int Get(in DateTime x) => x.Nanosecond; }
    private readonly struct GetDateTimeMinute : IInnerGet<DateTime, int> { public static int Get(in DateTime x) => x.Minute; }
    private readonly struct GetDateTimeMonth : IInnerGet<DateTime, int> { public static int Get(in DateTime x) => x.Month; }
    private readonly struct GetDateTimeSecond : IInnerGet<DateTime, int> { public static int Get(in DateTime x) => x.Second; }
    private readonly struct GetDateTimeTicks : IInnerGet<DateTime, long> { public static long Get(in DateTime x) => x.Ticks; }
    private readonly struct GetDateTimeTimeOfDay : IInnerGet<DateTime, TimeSpan> { public static TimeSpan Get(in DateTime x) => x.TimeOfDay; }
    private readonly struct GetDateTimeYear : IInnerGet<DateTime, int> { public static int Get(in DateTime x) => x.Year; }

    private readonly struct GetDateTimeOffsetDateTime : IInnerGet<DateTimeOffset, DateTime> { public static DateTime Get(in DateTimeOffset x) => x.DateTime; }
    private readonly struct GetDateTimeOffsetUtcDateTime : IInnerGet<DateTimeOffset, DateTime> { public static DateTime Get(in DateTimeOffset x) => x.UtcDateTime; }
    private readonly struct GetDateTimeOffsetLocalDateTime : IInnerGet<DateTimeOffset, DateTime> { public static DateTime Get(in DateTimeOffset x) => x.LocalDateTime; }
    private readonly struct GetDateTimeOffsetDate : IInnerGet<DateTimeOffset, DateTime> { public static DateTime Get(in DateTimeOffset x) => x.Date; }
    private readonly struct GetDateTimeOffsetDay : IInnerGet<DateTimeOffset, int> { public static int Get(in DateTimeOffset x) => x.Day; }
    private readonly struct GetDateTimeOffsetDayOfWeek : IInnerGet<DateTimeOffset, DayOfWeek> { public static DayOfWeek Get(in DateTimeOffset x) => x.DayOfWeek; }
    private readonly struct GetDateTimeOffsetDayOfYear : IInnerGet<DateTimeOffset, int> { public static int Get(in DateTimeOffset x) => x.DayOfYear; }
    private readonly struct GetDateTimeOffsetHour : IInnerGet<DateTimeOffset, int> { public static int Get(in DateTimeOffset x) => x.Hour; }
    private readonly struct GetDateTimeOffsetMillisecond : IInnerGet<DateTimeOffset, int> { public static int Get(in DateTimeOffset x) => x.Millisecond; }
    private readonly struct GetDateTimeOffsetMicrosecond : IInnerGet<DateTimeOffset, int> { public static int Get(in DateTimeOffset x) => x.Microsecond; }
    private readonly struct GetDateTimeOffsetNanosecond : IInnerGet<DateTimeOffset, int> { public static int Get(in DateTimeOffset x) => x.Nanosecond; }
    private readonly struct GetDateTimeOffsetMinute : IInnerGet<DateTimeOffset, int> { public static int Get(in DateTimeOffset x) => x.Minute; }
    private readonly struct GetDateTimeOffsetMonth : IInnerGet<DateTimeOffset, int> { public static int Get(in DateTimeOffset x) => x.Month; }
    private readonly struct GetDateTimeOffsetOffset : IInnerGet<DateTimeOffset, TimeSpan> { public static TimeSpan Get(in DateTimeOffset x) => x.Offset; }
    private readonly struct GetDateTimeOffsetTotalOffsetMinutes : IInnerGet<DateTimeOffset, int> { public static int Get(in DateTimeOffset x) => x.TotalOffsetMinutes; }
    private readonly struct GetDateTimeOffsetSecond : IInnerGet<DateTimeOffset, int> { public static int Get(in DateTimeOffset x) => x.Second; }
    private readonly struct GetDateTimeOffsetTicks : IInnerGet<DateTimeOffset, long> { public static long Get(in DateTimeOffset x) => x.Ticks; }
    private readonly struct GetDateTimeOffsetUtcTicks : IInnerGet<DateTimeOffset, long> { public static long Get(in DateTimeOffset x) => x.UtcTicks; }
    private readonly struct GetDateTimeOffsetTimeOfDay : IInnerGet<DateTimeOffset, TimeSpan> { public static TimeSpan Get(in DateTimeOffset x) => x.TimeOfDay; }
    private readonly struct GetDateTimeOffsetYear : IInnerGet<DateTimeOffset, int> { public static int Get(in DateTimeOffset x) => x.Year; }

    private readonly struct GetDateOnlyYear : IInnerGet<DateOnly, int> { public static int Get(in DateOnly x) => x.Year; }
    private readonly struct GetDateOnlyMonth : IInnerGet<DateOnly, int> { public static int Get(in DateOnly x) => x.Month; }
    private readonly struct GetDateOnlyDay : IInnerGet<DateOnly, int> { public static int Get(in DateOnly x) => x.Day; }
    private readonly struct GetDateOnlyDayOfWeek : IInnerGet<DateOnly, DayOfWeek> { public static DayOfWeek Get(in DateOnly x) => x.DayOfWeek; }
    private readonly struct GetDateOnlyDayOfYear : IInnerGet<DateOnly, int> { public static int Get(in DateOnly x) => x.DayOfYear; }
    private readonly struct GetDateOnlyDayNumber : IInnerGet<DateOnly, int> { public static int Get(in DateOnly x) => x.DayNumber; }

    private readonly struct GetTimeOnlyHour : IInnerGet<TimeOnly, int> { public static int Get(in TimeOnly x) => x.Hour; }
    private readonly struct GetTimeOnlyMinute : IInnerGet<TimeOnly, int> { public static int Get(in TimeOnly x) => x.Minute; }
    private readonly struct GetTimeOnlySecond : IInnerGet<TimeOnly, int> { public static int Get(in TimeOnly x) => x.Second; }
    private readonly struct GetTimeOnlyMillisecond : IInnerGet<TimeOnly, int> { public static int Get(in TimeOnly x) => x.Millisecond; }
    private readonly struct GetTimeOnlyMicrosecond : IInnerGet<TimeOnly, int> { public static int Get(in TimeOnly x) => x.Microsecond; }
    private readonly struct GetTimeOnlyNanosecond : IInnerGet<TimeOnly, int> { public static int Get(in TimeOnly x) => x.Nanosecond; }
    private readonly struct GetTimeOnlyTicks : IInnerGet<TimeOnly, long> { public static long Get(in TimeOnly x) => x.Ticks; }

    private readonly struct GetTimeSpanTicks : IInnerGet<TimeSpan, long> { public static long Get(in TimeSpan x) => x.Ticks; }
    private readonly struct GetTimeSpanDays : IInnerGet<TimeSpan, int> { public static int Get(in TimeSpan x) => x.Days; }
    private readonly struct GetTimeSpanHours : IInnerGet<TimeSpan, int> { public static int Get(in TimeSpan x) => x.Hours; }
    private readonly struct GetTimeSpanMilliseconds : IInnerGet<TimeSpan, int> { public static int Get(in TimeSpan x) => x.Milliseconds; }
    private readonly struct GetTimeSpanMicroseconds : IInnerGet<TimeSpan, int> { public static int Get(in TimeSpan x) => x.Microseconds; }
    private readonly struct GetTimeSpanNanoseconds : IInnerGet<TimeSpan, int> { public static int Get(in TimeSpan x) => x.Nanoseconds; }
    private readonly struct GetTimeSpanMinutes : IInnerGet<TimeSpan, int> { public static int Get(in TimeSpan x) => x.Minutes; }
    private readonly struct GetTimeSpanSeconds : IInnerGet<TimeSpan, int> { public static int Get(in TimeSpan x) => x.Seconds; }
    private readonly struct GetTimeSpanTotalDays : IInnerGet<TimeSpan, double> { public static double Get(in TimeSpan x) => x.TotalDays; }
    private readonly struct GetTimeSpanTotalHours : IInnerGet<TimeSpan, double> { public static double Get(in TimeSpan x) => x.TotalHours; }
    private readonly struct GetTimeSpanTotalMilliseconds : IInnerGet<TimeSpan, double> { public static double Get(in TimeSpan x) => x.TotalMilliseconds; }
    private readonly struct GetTimeSpanTotalMicroseconds : IInnerGet<TimeSpan, double> { public static double Get(in TimeSpan x) => x.TotalMicroseconds; }
    private readonly struct GetTimeSpanTotalNanoseconds : IInnerGet<TimeSpan, double> { public static double Get(in TimeSpan x) => x.TotalNanoseconds; }
    private readonly struct GetTimeSpanTotalMinutes : IInnerGet<TimeSpan, double> { public static double Get(in TimeSpan x) => x.TotalMinutes; }
    private readonly struct GetTimeSpanTotalSeconds : IInnerGet<TimeSpan, double> { public static double Get(in TimeSpan x) => x.TotalSeconds; }

    private readonly struct GetGuidVariant : IInnerGet<Guid, int> { public static int Get(in Guid x) => x.Variant; }
    private readonly struct GetGuidVersion : IInnerGet<Guid, int> { public static int Get(in Guid x) => x.Version; }
}
