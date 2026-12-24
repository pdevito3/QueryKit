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
/// Compares the reader with the grammar of v1 on generated texts. QK_FUZZ_MINUTES=10 makes a longer run with other seeds.
/// </summary>
/// <remarks>The listener of this class makes each rented array allocate, so the allocation tests must not run at the same time.</remarks>
[Collection("pooled arrays")]
public class FilterReaderFuzzTests(ITestOutputHelper output)
{
    private const int CasesForEachSeed = 2_000;

    [Fact]
    public void each_generated_text_reads_as_in_v1_and_returns_its_arrays()
    {
        var configs = GrammarConfigs.All.Select(x => (Name: x.Key, Config: x.Value, V1: V1Grammar.ConfigFor(x.Value))).ToList();
        var minutes = int.Parse(Environment.GetEnvironmentVariable("QK_FUZZ_MINUTES") ?? "0");
        var clock = Stopwatch.StartNew();
        using var arrays = new RentedArrays();
        var answers = new Dictionary<V1Grammar.Answer, int>();
        var unknown = 0;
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
                var (name, config, v1Config) = configs[i % configs.Count];
                var started = clock.Elapsed;
                var answer = Ask(text, config);
                slowest = clock.Elapsed - started > slowest ? clock.Elapsed - started : slowest;
                answers[answer] = answers.GetValueOrDefault(answer) + 1;

                var v1Answer = V1Grammar.Ask(text, v1Config);
                if (v1Answer == V1Grammar.Answer.Unknown)
                {
                    unknown++;
                }
                else
                {
                    answer.Should().Be(v1Answer, "seed {0} case {1} with config '{2}' is {3}", seed, i, name, text);
                }
            }

            seed++;
        }
        while (clock.Elapsed.TotalMinutes < minutes);

        CultureInfo.CurrentCulture = culture;
        arrays.NotReturned.Should().Be(0);
        arrays.Rented.Should().BePositive();
        output.WriteLine($"{seed * CasesForEachSeed} texts in {clock.Elapsed}, slowest read {slowest.TotalMilliseconds} ms, "
            + $"{arrays.Rented} arrays rented, {arrays.NotReturned} not returned, {string.Join(", ", answers)}, no answer from v1 for {unknown}");
    }

    private static V1Grammar.Answer Ask(string text, IQueryKitConfiguration? config)
    {
        var nodes = new SyntaxBuffer();
        try
        {
            FilterReader.Read(text, config, ref nodes);
            return V1Grammar.Answer.Accepts;
        }
        catch (ParsingException e)
        {
            var lines = text.Split('\n');
            e.Line.Should().BeInRange(1, lines.Length, text);
            e.Column.Should().BeInRange(1, lines[e.Line!.Value - 1].Length + 1, text);
            return V1Grammar.Answer.Rejects;
        }
        catch (QueryKitNestingDepthExceededException)
        {
            return V1Grammar.Answer.TooDeep;
        }
        catch (QueryKitInputLengthExceededException)
        {
            return V1Grammar.Answer.TooLong;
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
