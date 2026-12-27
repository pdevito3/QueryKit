namespace SharedTestingHelper.Fakes;

using LeanFake;
using QueryKit.WebApiTestProject.Entities;

[Fake<TestingPerson>]
public sealed partial class FakeTestingPerson
{
    private static string FirstName(Gen g) => g.Name.FirstName();
    private static string LastName(Gen g) => g.Name.LastName();
    private static string Title(Gen g) => g.Lorem.Sentence();
    private static DateTime? LocalDateTime(Gen g) => null;
}
