namespace QueryKit.UnitTests.Syntax;

using System.Buffers;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Globalization;
using Configuration;
using Exceptions;
using FluentAssertions;
using QueryKit.Syntax;
using Xunit.Abstractions;

/// <summary>
/// Reads generated texts. Each one is a filter or an error with a position. QK_FUZZ_MINUTES=10 makes a longer run with other seeds.
/// </summary>
/// <remarks>The listener of this class makes each rented array allocate, so the allocation tests must not run at the same time.</remarks>
[Collection("pooled arrays")]
public class FilterReaderFuzzTests(ITestOutputHelper output)
{
    private const int CasesForEachSeed = 2_000;

    private enum Answer { Accepts, Rejects, TooDeep, TooLong }

    [Fact]
    public void each_generated_text_is_read_or_refused_and_returns_its_arrays()
    {
        var configs = GrammarConfigs.All.Values.ToList();
        var minutes = int.Parse(Environment.GetEnvironmentVariable("QK_FUZZ_MINUTES") ?? "0");
        var clock = Stopwatch.StartNew();
        using var arrays = new RentedArrays();
        var answers = new Dictionary<Answer, int>();
        var slowest = TimeSpan.Zero;
        var seed = 0;
        var culture = CultureInfo.CurrentCulture;
        do
        {
            // An operator alias ignores case with the rules of the current culture
            CultureInfo.CurrentCulture = seed % 2 == 0 ? culture : CultureInfo.GetCultureInfo("tr-TR");
            var generator = new FilterGenerator(seed);
            for (var i = 0; i < CasesForEachSeed; i++)
            {
                var text = generator.Next();
                var started = clock.Elapsed;
                var answer = Ask(text, configs[i % configs.Count]);
                slowest = clock.Elapsed - started > slowest ? clock.Elapsed - started : slowest;
                answers[answer] = answers.GetValueOrDefault(answer) + 1;
            }

            seed++;
        }
        while (clock.Elapsed.TotalMinutes < minutes);

        CultureInfo.CurrentCulture = culture;
        answers.Keys.Should().BeEquivalentTo(Enum.GetValues<Answer>());
        arrays.NotReturned.Should().Be(0);
        arrays.Rented.Should().BePositive();
        output.WriteLine($"{seed * CasesForEachSeed} texts in {clock.Elapsed}, slowest read {slowest.TotalMilliseconds} ms, "
            + $"{arrays.Rented} arrays rented, {arrays.NotReturned} not returned, {string.Join(", ", answers)}");
    }

    private static Answer Ask(string text, IQueryKitConfiguration? config)
    {
        var nodes = new SyntaxBuffer();
        try
        {
            FilterReader.Read(text, config, ref nodes);
            return Answer.Accepts;
        }
        catch (ParsingException e)
        {
            var lines = text.Split('\n');
            e.Line.Should().BeInRange(1, lines.Length, text);
            e.Column.Should().BeInRange(1, lines[e.Line!.Value - 1].Length + 1, text);
            return Answer.Rejects;
        }
        catch (QueryKitNestingDepthExceededException)
        {
            return Answer.TooDeep;
        }
        catch (QueryKitInputLengthExceededException)
        {
            return Answer.TooLong;
        }
        finally
        {
            nodes.Dispose();
        }
    }

    /// <summary>Counts the node arrays that this thread rents from the shared pool and does not return.</summary>
    private sealed class RentedArrays : EventListener
    {
        private const int BufferRented = 1;
        private const int BufferReturned = 3;
        private readonly int _pool = ArrayPool<SyntaxNode>.Shared.GetHashCode();
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private readonly HashSet<int> _open = [];

        public int Rented { get; private set; }

        public int NotReturned => _open.Count;

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "System.Buffers.ArrayPoolEventSource")
            {
                EnableEvents(source, EventLevel.Verbose);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs written)
        {
            if (Environment.CurrentManagedThreadId != _thread || written.Payload is not [int buffer, _, int pool, ..] || pool != _pool)
            {
                return;
            }

            if (written.EventId == BufferRented)
            {
                Rented++;
                _open.Add(buffer);
            }
            else if (written.EventId == BufferReturned)
            {
                _open.Remove(buffer);
            }
        }
    }
}
