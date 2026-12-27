namespace SharedTestingHelper.Fakes.Recipes;

using LeanFake;
using QueryKit.WebApiTestProject.Entities.Recipes;
using QueryKit.WebApiTestProject.Entities.Recipes.Models;

[Fake<RecipeForCreation>]
public sealed partial class FakeRecipeForCreation
{
    private static string Visibility(Gen g) => g.PickRandom(VisibilityEnum.List.ToArray()).Name;
    private static string CollectionEmail(Gen g) => g.Internet.Email();
}
