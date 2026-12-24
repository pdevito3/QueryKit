namespace QueryKit.Harvest;

using System.Globalization;
using QueryKit.UnitTests.Syntax;

/// <summary>Gives the same generated texts to the grammar of v1 and to the v2 reader. QK_SEEDS=100 makes a longer run.</summary>
public class GeneratedTests
{
    private const int CasesForEachSeed = 2_000;

    [Fact]
    public void each_generated_text_is_recorded()
    {
        var configs = GrammarConfigs.All.ToList();
        var culture = CultureInfo.CurrentCulture;
        for (var seed = 0; seed < int.Parse(Cases.Setting("QK_SEEDS")); seed++)
        {
            // An operator alias ignores case with the rules of the current culture
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(seed % 2 == 0 ? "en-US" : "tr-TR");
            var generator = new FilterGenerator(seed);
            for (var i = 0; i < CasesForEachSeed; i++)
            {
                var (name, config) = configs[i % configs.Count];
                Recorder.Generated($"generated/{seed}/{i} {name}", generator.Next(), config);
            }
        }

        CultureInfo.CurrentCulture = culture;
    }
}
