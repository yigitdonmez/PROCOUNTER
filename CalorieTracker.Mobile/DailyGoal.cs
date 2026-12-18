namespace CalorieTracker.Mobile;

// Kept on this phone only. A macro goal of 0 means "no goal for this macro".
public record DailyGoal(double Calories, double Protein, double Carbs, double Fat)
{
    public const double MinCalories = 1000;
    public const double MaxCalories = 10000;
    public const double MaxMacro = 2000;

    private const string CaloriesKey = "DailyGoalCalories";
    private const string ProteinKey = "DailyGoalProtein";
    private const string CarbsKey = "DailyGoalCarbs";
    private const string FatKey = "DailyGoalFat";

    // A common balanced split: 25% protein, 45% carbs, 30% fat (4, 4 and 9 kcal per gram).
    public static DailyGoal FromCalories(double calories) => new(
        calories,
        Math.Round(calories * 0.25 / 4),
        Math.Round(calories * 0.45 / 4),
        Math.Round(calories * 0.30 / 9));

    public static DailyGoal? Load()
    {
        double calories = Preferences.Default.Get(CaloriesKey, 0.0);
        if (calories <= 0) return null;
        return new DailyGoal(
            calories,
            Preferences.Default.Get(ProteinKey, 0.0),
            Preferences.Default.Get(CarbsKey, 0.0),
            Preferences.Default.Get(FatKey, 0.0));
    }

    public void Save()
    {
        Preferences.Default.Set(CaloriesKey, Calories);
        Preferences.Default.Set(ProteinKey, Protein);
        Preferences.Default.Set(CarbsKey, Carbs);
        Preferences.Default.Set(FatKey, Fat);
    }

    public static void Clear()
    {
        foreach (var key in new[] { CaloriesKey, ProteinKey, CarbsKey, FatKey }) Preferences.Default.Remove(key);
    }
}
