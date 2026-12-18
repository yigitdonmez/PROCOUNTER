using CalorieTracker.Mobile.Resources.Strings;
using CalorieTracker.Shared;

namespace CalorieTracker.Mobile;

// One panel in the list: a meal with its total, or all foods when the list is sorted another way.
public record MealGroup(MealType? Meal, List<FoodRow> Rows)
{
    public bool HasTitle => Meal != null;
    public string Total => $"{Rows.Sum(r => r.Food.Calories):N0} kcal";
}

public record FoodRow(FoodItemDto Food, bool IsNew, bool IsFirst)
{
    public string Calories => $"{Food.Calories:N0}";
    public string Protein => $"{AppResources.ProteinShort} {Food.ProteinGrams:0}";
    public string Carbs => $"{AppResources.CarbsShort} {Food.CarbsGrams:0}";
    public string Fat => $"{AppResources.FatShort} {Food.FatGrams:0}";
    public bool ShowDivider => !IsFirst;
}
