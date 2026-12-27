namespace QueryKit.Harvest;

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Configuration;
using Exceptions;
using WebApiTestProject.Entities;
using WebApiTestProject.Entities.Recipes;

/// <summary>The cases that the v1 tests do not have. Each test asserts that it wrote as many cases as its lists multiply to.</summary>
[SameSeed]
public class MatrixTests
{
    private static readonly string[] Operators =
        ["==", "!=", ">", "<", ">=", "<=", "@=", "_=", "_-=", "!@=", "!_=", "!_-=", "^^", "!^^", "~~", "!~", "#==", "#!=", "#>", "#<", "#>=", "#<=", "^$", "!^$"];

    // A property, then values that fit it. The first value also goes into a list.
    private static readonly (string Property, string[] Values)[] Properties =
    [
        ("Name", ["\"salt\"", "\"\"", "\" salt \"", "salt", "\"SALT\"", "\"ß\"", "\"İ\"", "\"null\"", "\"[a, b]\"", "\"a\\\"b\"", "Title", "\"Title\"", "5"]),
        ("Title", ["\"lamb\"", "\"\"\"lamb is \"great\" on\"\"\"", "\"\"\" \"hi\" \"\"\"", "\"\"\"  x  \"\"\"", "\"\"\"   \"\"\"", "\"\"\"\"\"a\"\"\"\"\"", "\"(((\"", "\"a && b\"", "\"a == b\"", "\"\n\""]),
        ("Initial", ["\"a\"", "\"ab\"", "\"\"", "a", "97"]),
        ("Active", ["true", "false", "TRUE", "\"true\"", "1", "yes"]),
        ("Favorite", ["true", "\"false\"", "0"]),
        ("Small", ["1", "255", "256", "-1"]),
        ("Shorter", ["2", "-2", "32768"]),
        ("Age", ["25", "\"25\"", "-10", "+25", "025", "2147483648", "25.0", "25.5", "1e2", "0x10", " 25 ", "abc", "\"abc\"", "\"\"", "--25", "1,000"]),
        ("Rating", ["5", "\"5\"", "-1", "4.5", "null", "NULL", "\"null\""]),
        ("Big", ["10000000000", "-1", "9223372036854775808"]),
        ("Unsigned", ["25", "-1", "4294967296"]),
        ("Price", ["100.5", "25", ".5", "5.", "-0.01", "1e2", "\"100.5\"", "79228162514264337593543950336", "100,5"]),
        ("Cost", ["10", "10.0", "-0.5"]),
        ("Weight", ["1.5", "-1.5e10", "NaN", "\"NaN\"", "1e999", "Infinity"]),
        ("Rate", ["0.1", "\"Infinity\"", "25"]),
        ("Ratio", ["2.5", "0", "1e39"]),
        ("Level", ["\"High\"", "High", "\"high\"", "3", "\"3\"", "99", "\"Nope\"", "Nope", "\"Low, Medium\"", "\"\""]),
        ("MaybeLevel", ["\"Low\"", "2", "\"Nope\""]),
        ("Id", ["\"6d623e92-d2cf-4496-a2df-f49fa77328ee\"", "6d623e92-d2cf-4496-a2df-f49fa77328ee", "\"6D623E92D2CF4496A2DFF49FA77328EE\"", "\"{6d623e92-d2cf-4496-a2df-f49fa77328ee}\"", "\"6d623e92\"", "\"\""]),
        ("ParentId", ["\"8b1f0a62-4a5e-4c52-9f39-2a8d8a1c9e11\"", "\"nope\""]),
        ("CreatedAt", ["\"2022-07-01T00:00:03Z\"", "2022-07-01T00:00:03Z", "\"2022-07-01\"", "2022-07-01", "\"2022-07-01T00:00:03\"", "\"2022-07-01T01:00:03+01:00\"", "\"2022-07-01T00:00:03.678722\"", "2022-07-01T00:00:03.678722Z", "2022-07-01T00:00:03Z.5", "\"07/01/2022\"", "\"2022-13-01\"", "\"nope\"", "2022"]),
        ("EndedAt", ["\"2022-07-02\"", "\"2022-07-02T00:00:00Z\"", "\"\""]),
        ("SpecificDate", ["\"2022-07-01T00:00:03Z\"", "\"2022-07-01T01:00:03+01:00\"", "2022-07-01T01:00:03+01:00", "\"2022-07-01\"", "\"2022-07-01T00:00:03\"", "\"nope\""]),
        ("MaybeDate", ["\"2022-06-30T23:00:03Z\"", "\"2022-07-01T00:00:03+01:00\""]),
        ("Birthday", ["\"2022-07-01\"", "2022-07-01", "\"2022-07-01T00:00:03Z\"", "\"1.7.2022\"", "\"2022-02-30\""]),
        ("MaybeDay", ["\"2022-07-02\"", "\"nope\""]),
        ("Time", ["\"12:30:00\"", "12:30:00", "\"12:30\"", "\"12:30:00.678722\"", "12:30:00.678722", "\"12:30:00.5\"", "\"25:00:00\"", "\"12:30 PM\""]),
        ("MaybeTime", ["\"12:30:00.5\"", "\"nope\""]),
        ("Length", ["\"01:30:00\"", "01:30:00", "90"]),
        ("Code", ["\"7\"", "7", "\"nope\""]),
        ("Email", ["\"hello@gmail.com\"", "\"\""]),
        ("Email.Value", ["\"hello@gmail.com\"", "hello@gmail.com"]),
        ("Author.Name", ["\"lamb\"", "Title"]),
        ("Author.Score", ["3", "\"x\""]),
        ("Author.Home.City", ["\"Paris\""]),
        ("Author", ["\"x\""]),
        ("Tags", ["\"winner\"", "\"a,b\"", "\"\"", "1"]),
        ("Labels", ["\"a\"", "a"]),
        ("Numbers", ["1", "\"1\"", "\"x\""]),
        ("Keys", ["\"6d623e92-d2cf-4496-a2df-f49fa77328ee\"", "\"x\""]),
        ("Levels", ["\"High\"", "3"]),
        ("Parts", ["1", "\"x\""]),
        ("Parts.Name", ["\"salt\"", "\"\""]),
        ("Parts.Stock", ["3", "0"]),
        ("Parts.Tags", ["\"dry\""]),
        ("Tags.Count", ["2"]),
        ("Name.Length", ["4"]),
        ("CreatedAt.Year", ["2022"])
    ];

    private static readonly string[] Filters =
    [
        // Groups, precedence, spacing, letter case
        "Age > 1", "Age>1", "  Age  >  1  ", "Age > 1\n&& Age < 50", "\tAge > 1\t", "age > 1", "AGE > 1", "(Age > 1)", "( Age > 1 )", "((Age > 1))", "(((Age > 1)))",
        "Age > 1 && Age < 50 || Name == \"salt\"", "Age > 1 || Age < 50 && Name == \"salt\"", "(Age > 1 || Age < 50) && Name == \"salt\"", "Age > 1&&Age < 50||Age == 9",
        "(Name == \"salt\" && (Age >= 5 || (Rating < 4 && Title == null))) || (Active == true && !(Age > 1))", "((Age > 1) && (Age < 50)) || ((Age == 9))",
        "Age > 1 && (Age < 50", "Age > 1) && Age < 50", "()", "(())", "(Age > 1)(Age < 2)", "(Age > 1) (Age < 2)", "((Age > 1) || Age > 2) && Name != null",
        // Null
        "Title == null", "Title != null", "Title ==* null", "Title @= null", "Title _= null", "Title ^^ [null, \"lamb\"]", "Title ^^ [\"null\"]", "Rating == null", "Rating != null", "Rating > null", "Age == null", "Author == null", "Author != null",
        "Tags == null", "Labels == null", "Labels #== 0", "Labels ^$ null", "Email == null", "Email.Value == null", "null == Title", "null == null", "MaybeLevel != null", "ParentId == null",
        // Lists
        "Age ^^ [9, 25]", "Age ^^ [9,25]", "Age ^^ [ 9 , 25 ]", "Age ^^ []", "Age ^^ [9]", "Age ^^ [9,]", "Age ^^ [,9]", "Age ^^ [9 25]", "Age ^^ [9, \"25\"]", "Age ^^ [9, x]", "Age ^^ [9", "Age ^^ 9]", "Age ^^ 9", "Age == [9]", "Age ^^ [[9]]",
        "Name ^^ [\"salt\", \"SALT\"]", "Name ^^* [\"salt\"]", "Name !^^ [\"salt\"]", "Name !^^* [\"salt\"]", "Name ^^ [salt, SALT]", "Name ^^ [\"a, b\", \"salt\"]", "Name ^^ \"[salt, SALT]\"", "Name ^^ \"[\"", "Name ^^ [\"\"]", "Name == \"[salt]\"", "Name ^^ [\"\"\"salt\"\"\"]",
        "Rating ^^ [5, null]", "Level ^^ [\"High\", 1]", "Level ^^* [\"high\"]", "Tags ^^ [\"winner\", \"a,b\"]", "Tags %^^ [\"winner\", \"sweet\"]", "Tags !^^ [\"winner\"]", "Tags ^^* [\"WINNER\"]", "Numbers ^^ [1, 25]", "Parts.Name ^^ [\"salt\"]", "Id ^^ [\"6d623e92-d2cf-4496-a2df-f49fa77328ee\", \"8b1f0a62-4a5e-4c52-9f39-2a8d8a1c9e11\"]",
        "CreatedAt ^^ [\"2022-07-01T00:00:03Z\", 2030-01-01]", "SpecificDate ^^ [\"2022-07-01T00:00:03Z\"]", "Birthday ^^ [\"2022-07-01\", \"1999-12-31\"]", "Price ^^ [100.5, 0.01]",
        // Quotes and raw strings
        "Name == \"salt", "Name == salt\"", "Name == \"salt\"\"", "Name == \"\"salt\"\"", "Name == \"\"\"salt\"\"\"", "Name == \"\"\"salt\"\"", "Name == \"\"\"\"", "Name == \"\"\"\"\"\"", "Name == 'salt'", "Name == \"salt\" \"x\"", "FirstName == \"\"\" \"hi\" \"\"\"", "Status == \"(x) && y || z\"", "Type == \"%\"", "Category @=* \"*\"", "Name @= \"va?\"", "Name @=* \"ÇA\"",
        // Property against property, and an unquoted right side
        "FirstName == LastName", "FirstName != LastName", "Age > Rating", "Rating > Age", "Price > Age", "Cost == Price", "Weight == Rate", "Title == Author.Name", "Author.Name == Title", "Author.Name == Author.Home.City", "Title @= Name", "Title ==* Name", "Age == Name", "Name == Age", "CreatedAt < EndedAt", "CreatedAt < SpecificDate", "Id == ParentId", "Level == MaybeLevel", "Title == Nope", "Title == Nope.Name", "Title == Author.Nope", "Age > Nope", "Name == lamb", "9 == Age", "\"salt\" == Name", "Active == Favorite", "Type == Status", "Tags == Labels", "Name ^^ Tags", "Age ^^ Numbers", "Tags ^$ Name", "Name == Parts.Name",
        // Arithmetic
        "(Age + Rating) > 14", "(Age + 1) > 10", "(1 + Age) > 10", "Age + 1 > 10", "(Age - 18) >= 0", "(Age * 2) == 18", "(Price / Cost) > 10", "(Age / 0) > 1", "(Price / 0) > 1", "(Big % 2) == 0", "(Age + Age * 2) == 27", "((Age + Age) * 2) == 36", "(Price - Cost) > Age", "(Age + 1) == (Rating + 5)", "(Age + 1.5) == 10.5", "(Price * 1.1 + Weight) <= 200", "(Name + 1) > 2", "(Age + Name) > 2", "(Age + \"1\") > 2", "(Age + Nope) > 2", "(Age +) > 2", "(+ Age) > 2", "(Age ++ 1) > 2", "(-Age) > 2", "(Age - -1) > 2", "(Age + null) > 2", "(Age + 1) > \"x\"", "(Age + 1) > null", "(Age + 1) == \"10\"", "(Age + 1) @= 1", "(Age + 1) ^^ [10]", "(Author.Score + 1) > 3", "(Tags.Count + 1) > 1", "(Weight * 2) > 1", "(Ratio + Weight) > 1", "(Small + Shorter) > 1", "(Unsigned - 1) > 0", "(Age + 1", "((Age + 1) > 5) && Active == true", "Age > (Rating + 1)", "Age > 1 + 1", "(Age % 2) == 1 || (Age * Rating) < 0", "(CreatedAt - EndedAt) > 1", "(Age) > 1", "(9223372036854775807 + Big) > 0", "(Age * 2147483647) > 0",
        // Property lists
        "(Name, Title) == \"lamb\"", "(Name, Title) != \"lamb\"", "(Name,Title)==\"lamb\"", "( Name , Title , FirstName ) @=* \"JA\"", "(Name, Title) !@=* \"l\"", "(Name) == \"salt\"", "(Name, Name) == \"salt\"", "(Age, Rating, Price) > 24", "(Age, Name) == 9", "(Age, Name) == \"x\"", "(Name, Nope) == \"salt\"", "(Nope, Nada) == \"salt\"", "(Name, ) == \"salt\"", "(, Name) == \"salt\"", "(Name Title) == \"salt\"", "(Name, Title) ^^ [\"salt\", \"lamb\"]", "(Name, Title) !^^ [\"salt\", \"lamb\"]", "(Tags, Labels) ^$ \"winner\"", "(Tags, Labels) !^$ \"winner\"", "(Tags, Labels) #> 1", "(Author.Name, Title) == \"lamb\"", "(Parts.Name, Name) == \"salt\"", "(Name, Title) == null", "(Name, Title) != null", "(Name, Title) == FirstName", "((Name, Title) == \"lamb\")", "((Name, Title) == \"lamb\" || Age == 25) && Status == \"Inactive\"", "(Level, MaybeLevel) == \"Low\"", "(Name, Tags) @= \"s\"", "(Name, Title) %== \"salt\"", "(Name, Title)",
        // Collections
        "Tags ^$ \"winner\"", "Tags ^$* \"WINNER\"", "Tags !^$ \"winner\"", "Tags !^$* \"WINNER\"", "Tags %^$ \"winner\"", "Tags == \"winner\"", "Tags %== \"winner\"", "Tags @=* \"WIN\"", "Tags != \"winner\"", "Tags %!= \"winner\"", "Tags #== 2", "Tags #> 0", "Tags #> \"x\"", "Tags #> -1", "Tags #> 1.5", "Name #== 4", "Age #> 1", "Age ^$ 9", "Name ^$ \"s\"", "Name %== \"salt\"", "Age %> 1", "Parts.Name == \"salt\"", "Parts.Name ==* \"salt\"", "Parts.Name %== \"salt\"", "Parts.Stock > 2", "Parts.Stock %>= 0", "Parts.Stock #== 2", "Parts #>= 1", "Parts.Tags ^$ \"dry\"", "Parts.Tags == \"dry\"", "Parts.Tags #> 0", "Parts.Tags.Count == 1", "Parts.Nope == 1", "Parts == null", "Keys ^$ \"6d623e92-d2cf-4496-a2df-f49fa77328ee\"", "Levels ^$ \"High\"", "Levels ^$ 3", "Numbers ^$ 1", "Numbers > 2", "Numbers %> 0",
        // Query names, derived properties, custom operations, conversions, prevented and unknown properties
        "nm == \"salt\"", "NM == \"salt\"", "first == \"Jane\"", "FirstName == \"Jane\"", "years-old > 5", "years > 5", "lastname == \"lamb\"", "lastname @=* \"LAMB\"", "email == \"hello@gmail.com\"", "email ==* \"hello@gmail.com\"", "email @= \"gmail\"", "email ^^ [\"hello@gmail.com\"]", "chef == \"lamb\"", "chef == Title", "partTags == \"dry\"", "partTags ^$ \"dry\"", "partNames @=* \"SAL\"", "(nm, chef) == \"salt\"", "(years-old + 1) > 5", "(years + 1) > 5", "Title == nm", "nm == \"nm == 1\"",
        "fullname @=* \"jane\"", "fullname == \"John John\" && Age >= 18", "adult_johns == true", "adult_johns != true", "adult_johns == Active", "profit > 50", "(profit + 1) > 50", "(fullname, Name) @= \"Jane\"", "Name == fullname", "stockOver > 2", "stockOver == \"x\"", "stockOver > 1.5", "stockOver > null", "stockOver ^^ [1]", "isActive == true", "isActive != true", "isAfterDate == \"2022-07-01T00:00:03Z\"", "isAfterDate == 2025-01-01", "isAfterDate == \"nope\"", "named == \"salt\"", "(stockOver, Name) == 1", "(stockOver + 1) > 2", "Name == stockOver",
        "Code == \"7\"", "Code == 7", "Code ^^ [\"7\", \"12\"]", "Code != \"7\"", "Code > \"7\"", "Code == null", "Code.Value == 7", "Code @= \"7\"", "Email @= \"x\"", "Name ~~ \"sugar\"", "Name !~ \"sugar\"", "Title ~~ \"l\"", "Age ~~ 9",
        "Title == \"lamb\" || Age > 100", "Title == \"lamb\" && Age > 100", "Age > 100 || (Title == \"lamb\" || Nope == 1)", "(Title, Name) == \"salt\"", "(Title, Tags) == \"salt\"", "Name == Title", "(Age + 1) > 3 && Name == \"salt\"", "Tags ^$ \"winner\" || Name == \"x\"", "Author.Name == \"lamb\"", "Author == \"lamb\"", "author.name == \"lamb\"",
        "Nope == 1", "Nope == \"x\" || Age > 100", "Age > 100 && Nope == \"x\"", "Nope.Deeper == 1", "Author.Nope == 1", "Author.Name.Length > 1", "Author.Home.City == \"Paris\"", "Author.Home.City.Length == 5", "Nope ^^ [1]", "Nope @=* \"x\"", "Nope == Nada", "(Nope + 1) > 2", "Nope", "Item == 1", "GetType == 1", "Name.Chars == 1",
        // Word operators
        "Name eq \"salt\"", "Name eqi \"salt\"", "Name eq \"salt\" and Age gt 5", "Name eq \"salt and pepper\" or Age lte 25", "Name eq \"salt\"and Age gt 5", "Name in [\"salt\"]", "Name ct \"al\"", "Name ctci \"al\"", "Tags has \"winner\"", "Tags hasi \"WINNER\"", "Tags count> 1", "Age gt5", "Agegt 5", "Name == \"salt\" and Age > 5", "Name neq \"eq\"", "(Name eq \"salt\" or Name eq \"SALT\") and Age gt 1", "Name EQ \"salt\"",
        // Malformed
        "", " ", "&&", "||", "Age", "Age >", "> 1", "Age > 1 &&", "&& Age > 1", "Age > 1 || ", "Age > 1 & Age < 2", "Age > 1 | Age < 2", "Age > 1 Age < 2", "Age > 1, Age < 2", "Age = 1", "Age === 1", "Age => 1", "Age =< 1", "Age <> 1", "Age !> 1", "Age ! = 1", "! Age == 1", "!(Age == 1)", "not Age == 1", "Age == 1;", "Age == 1 --", "Age == 1 // x", "Age == $1", "Age == {1}", "Age == @", "Age @ 1", "Age == 1 2", "Age == == 1", "Age == 1 == 1", "Age .. Name == 1", ".Age == 1", "Age. == 1", "Author..Name == 1", "Author. Name == 1", "1Age == 1", "Age-1 == 1", "_Age == 1", "Äge == 1", "Name == ☃", "Name == \"☃\"", "Name\0 == 1", "Name == \u00a0\"salt\"", "Name ==\r\n\"salt\"", "Favorite", "Title == \"chicken & waffles\" && Favorite", "Active == true && ", "%Age == 1", "Age %%== 1", "Age ==** 1", "Age == *", "#Age > 1", "[Age] == 1", "\"Age\" == 1", "Name == \"\\\"", "Name == \"a\\\\\"", "Name == \\"
    ];

    // A filter that joins the list above changes the typing mistake in each filter after it, so later filters have their own list
    private static readonly string[] MoreFilters =
    [
        "Shorter < Unsigned", "Unsigned >= Rating", "(Unsigned + -1) > 0",
        "Parts.Name ==* Title", "Parts.Name !=* Title", "Parts.Name %==* Title", "Parts.Name !^$* Title", "Parts.Name == Title", "Tags ==* Title"
    ];

    private static readonly string[] Sorts =
    [
        "Name", "name", "Name asc", "Name desc", "Name ASC", "Name DESC", "-Name", "- Name", "-Name asc", "+Name", "Name  desc", "Name\tdesc", " Name desc ", "Name desc extra", "Name down", "Name,Age", "Name, Age desc", "Status desc, -Age", "Status,,Age", ",", ",Name", "Name,", "", " ", "-", "Status; Age",
        "Title", "Title desc, Name", "Rating", "Rating desc", "Price", "Weight desc", "Level", "MaybeLevel desc", "Id", "ParentId", "CreatedAt desc", "SpecificDate", "MaybeDate", "Birthday", "Time desc", "Length", "Active, Age", "Favorite", "Initial", "Code", "Email", "Email.Value", "Author", "Author.Name", "Author.Score desc", "Author.Home.City, Age", "author.home.city", "Author.Nope", "Tags", "Tags.Count", "Tags.Count desc, Name", "Labels", "Numbers", "Parts", "Parts.Name", "Name.Length", "CreatedAt.Year", "Nope", "Nope desc", "Name, Nope", "Nope.Deeper", "Name.", ".Name", "Age + 1", "(Name)", "\"Name\"", "Name == 1",
        "nm", "nm desc, Age", "first", "FirstName", "years", "years desc", "years-old", "lastname", "email", "chef", "chef desc", "partTags", "fullname", "fullname desc", "adult_johns, Age", "profit", "stockOver", "named", "Age desc, first", "Title, -Age", "Title asc, -Age"
    ];

    [Fact]
    public void Every_operator_on_every_property()
    {
        // Each operator, alone, with *, with %, and with both, on a fit value, an unfit value, null, and a list
        string[] forms = [.. Operators, .. Operators.Select(x => $"{x}*"), .. Operators.Select(x => $"%{x}"), .. Operators.Select(x => $"%{x}*")];
        Expect(forms.Length * Properties.Length * 4, () =>
        {
            foreach (var (property, values) in Properties)
            foreach (var form in forms)
            foreach (var value in new[] { values[0], "\"oops\"", "null", $"[{values[0]}]" })
                Filter("operator", "no config", $"{property} {form} {value}", null);
        });
    }

    [Theory]
    [InlineData("no config", "")]
    [InlineData("no config", "de-DE")]
    [InlineData("parameters, upper", "tr-TR")]
    [InlineData("computed", "")]
    public void Every_value(string configName, string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            string[] forms = ["==", "!=", ">", "==*", "@=*", "^^"];
            var config = Configs.ForThing.Single(x => x.Name == configName).Config;
            Expect(forms.Length * Properties.Sum(x => x.Values.Length), () =>
            {
                foreach (var (property, values) in Properties)
                foreach (var value in values)
                foreach (var form in forms)
                    Filter($"value {culture}", configName, $"{property} {form} {(form == "^^" ? $"[{value}, {value}]" : value)}", config);
            });
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void Every_pair_with_a_null_or_an_error_on_each_side()
    {
        string[] forms = ["A.{0} == B.{1}", "A.{0} != B.{1}", "A.{0} > B.{1}", "A.{0} <= B.{1}", "Items.{0} == B.{1}", "Items.{0} > B.{1}", "(A.{0} + B.{1}) > B.{0}", "(A.{0} - B.{1}) > (B.{0} - A.{1})", "((A.{0} / B.{1}) * A.{1}) <= (B.{0} - A.{0})"];
        Expect(forms.Length * Side.Members.Length * Side.Members.Length * Pair.Rows.Length, () =>
        {
            foreach (var form in forms)
            foreach (var left in Side.Members)
            foreach (var right in Side.Members)
            for (var i = 0; i < Pair.Rows.Length; i++)
                Recorder.Filter($"pair/row {i}", string.Format(CultureInfo.InvariantCulture, form, left, right), null, [Pair.Rows[i]]);
        });
    }

    [Fact]
    public void Every_mixed_filter()
    {
        Expect(Mixed.Filters.Length * Mixed.Rows.Count, () =>
        {
            foreach (var filter in Mixed.Filters)
            for (var i = 0; i < Mixed.Rows.Count; i++)
                Recorder.Filter($"mixed/row {i}", filter, null, [Mixed.Rows[i]]);
        });
    }

    [Fact]
    public void Every_filter_with_every_configuration() => ForEachConfig("filter", Filters, Filter);

    [Fact]
    public void More_filters_with_every_configuration() => ForEachConfig("more filter", MoreFilters, Filter);

    [Fact]
    public void Every_sort_with_every_configuration() => ForEachConfig("sort", Sorts, Sort);

    [Fact]
    public void Readme_examples()
    {
        // Every quoted string in a code block or in inline code, also when it is not a filter
        var readme = File.ReadAllText(Path.Combine(CorpusFolder(), "README.md"));
        var strings = Regex.Matches(readme, """(?s)("{3,})(?<text>.+?)\1(?!")|"(?<text>[^"\n]+)"(?=;)|`(?<text>[^`\n]+)`""").Select(x => x.Groups["text"].Value).Distinct().ToArray();
        Assert.True(strings.Length > 200, $"The README has {strings.Length} strings");
        ForEachConfig("readme filter", strings, Filter);
        ForEachConfig("readme sort", strings, Sort);
    }

    [Fact]
    public void Harvested_strings_with_other_configurations()
    {
        // The inputs come from the v1 run, so both sides get the same list
        var harvested = Harvested();
        Expect(harvested.Count * Configs.ForAnyType.Length, () =>
        {
            foreach (var (type, kind, input) in harvested)
            foreach (var (name, config) in Configs.ForAnyType)
            {
                var id = $"harvest again/{name}";
                switch (type, kind)
                {
                    case (nameof(TestingPerson), "filter"): Recorder.Filter(id, input, config, StandardRows.For<TestingPerson>()); break;
                    case (nameof(TestingPerson), _): Recorder.Sort(id, input, config, StandardRows.For<TestingPerson>()); break;
                    case (_, "filter"): Recorder.Filter(id, input, config, StandardRows.For<Recipe>()); break;
                    default: Recorder.Sort(id, input, config, StandardRows.For<Recipe>()); break;
                }
            }
        });
    }

    [Fact]
    public void Filters_with_one_typing_mistake()
    {
        const int mistakes = 5;
        const string alphabet = "()[]\"&|=!<>@_-^$~#%*.,+/ a1\\";
        var random = new Random(1);
        string[] filters = [.. Filters.Where(x => x.Length > 0), .. Harvested().Where(x => x is { Type: nameof(TestingPerson), Kind: "filter", Input.Length: < 200 and > 0 }).Select(x => x.Input)];
        Expect(filters.Length * mistakes, () =>
        {
            foreach (var filter in filters)
            for (var i = 0; i < mistakes; i++)
            {
                var at = random.Next(filter.Length);
                var other = alphabet[random.Next(alphabet.Length)];
                var mistake = random.Next(3) switch { 0 => filter.Remove(at, 1), 1 => filter.Insert(at, $"{other}"), _ => filter.Remove(at, 1).Insert(at, $"{other}") };
                Filter("mistake", "no config", mistake, null);
            }
        });
    }

    private static void ForEachConfig(string group, string[] inputs, Action<string, string, string, IQueryKitConfiguration?> run)
        => Expect(inputs.Length * Configs.ForThing.Length, () =>
        {
            foreach (var (name, config) in Configs.ForThing)
            foreach (var input in inputs)
                run(group, name, input, config);
        });

    private static void Filter(string group, string configName, string input, IQueryKitConfiguration? config) => Recorder.Filter($"{group}/{configName}", input, config, Thing.Rows);

    private static void Sort(string group, string configName, string input, IQueryKitConfiguration? config) => Recorder.Sort($"{group}/{configName}", input, config, Thing.Rows);

    private static List<(string Type, string Kind, string Input)> Harvested()
        => [.. File.ReadLines(Environment.GetEnvironmentVariable("QK_HARVESTED") ?? throw new InvalidOperationException("Set QK_HARVESTED to the harvest of v1. tools/diff.sh does this."))
            .Select(x => JsonDocument.Parse(x).RootElement)
            .Select(x => (x.GetProperty("type").GetString()!, x.GetProperty("kind").GetString()!, x.GetProperty("input").GetString()!))
            .Where(x => x.Item1 is nameof(TestingPerson) or nameof(Recipe) && x.Item3.Length < 10_000)
            .Distinct().Order()];

    private static void Expect(int count, Action run)
    {
        var before = Recorder.Written;
        run();
        Assert.Equal(count, Recorder.Written - before);
    }

    private static string CorpusFolder([System.Runtime.CompilerServices.CallerFilePath] string file = "") => Path.Combine(Path.GetDirectoryName(file)!, "obj/corpus");
}
