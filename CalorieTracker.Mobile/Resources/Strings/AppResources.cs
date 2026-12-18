using System.Reflection;
using System.Resources;
using System.Globalization;

namespace CalorieTracker.Mobile.Resources.Strings;

public static class AppResources
{
    private static readonly ResourceManager ResourceManager = 
        new ResourceManager("CalorieTracker.Mobile.Resources.Strings.AppResources", typeof(AppResources).Assembly);

    public static CultureInfo? Culture { get; set; }
    private static string GetString(string name) => ResourceManager.GetString(name, Culture) ?? name;

    public static string Today => GetString("Today");
    public static string Yesterday => GetString("Yesterday");
    public static string Protein => GetString("Protein");
    public static string Carbs => GetString("Carbs");
    public static string Fat => GetString("Fat");
    public static string FoodInputPlaceholder => GetString("FoodInputPlaceholder");
    public static string Add => GetString("Add");
    public static string Sort => GetString("Sort");
    public static string SortCriteria => GetString("SortCriteria");
    public static string Cancel => GetString("Cancel");
    public static string ByMeal => GetString("ByMeal");
    public static string ByCalorieDesc => GetString("ByCalorieDesc");
    public static string ByProteinDesc => GetString("ByProteinDesc");
    public static string ByCarbsDesc => GetString("ByCarbsDesc");
    public static string ByFatDesc => GetString("ByFatDesc");
    public static string ByName => GetString("ByName");
    public static string ApiError => GetString("ApiError");
    public static string Code => GetString("Code");
    public static string Ok => GetString("Ok");
    public static string ConnectionError => GetString("ConnectionError");
    public static string Delete => GetString("Delete");
    public static string AdjustWeight => GetString("AdjustWeight");
    public static string ChangeMeal => GetString("ChangeMeal");
    public static string EnterNewAmount => GetString("EnterNewAmount");
    public static string SelectMeal => GetString("SelectMeal");
    public static string Morning => GetString("Morning");
    public static string Noon => GetString("Noon");
    public static string Evening => GetString("Evening");
    public static string Snack => GetString("Snack");
    public static string UnknownMeal => GetString("UnknownMeal");
    public static string ServerUnreachable => GetString("ServerUnreachable");
    public static string DataError => GetString("DataError");
    public static string Settings => GetString("Settings");
    public static string Language => GetString("Language");
    public static string TooManyRequests => GetString("TooManyRequests");
    public static string EntryRejected => GetString("EntryRejected");
    public static string ServerError => GetString("ServerError");
    public static string SessionInvalid => GetString("SessionInvalid");
    public static string SessionInvalidMessage => GetString("SessionInvalidMessage");
    public static string StartNewSession => GetString("StartNewSession");
    public static string FoodNotRecognized => GetString("FoodNotRecognized");
    public static string FoodNotRecognizedMessage => GetString("FoodNotRecognizedMessage");
    public static string InvalidAmount => GetString("InvalidAmount");
    public static string ProteinShort => GetString("ProteinShort");
    public static string CarbsShort => GetString("CarbsShort");
    public static string FatShort => GetString("FatShort");
    public static string DailyGoal => GetString("DailyGoal");
    public static string SetGoal => GetString("SetGoal");
    public static string KcalLeft => GetString("KcalLeft");
    public static string KcalOver => GetString("KcalOver");
    public static string GoalReached => GetString("GoalReached");
    public static string GoalHint => GetString("GoalHint");
    public static string GoalRange => GetString("GoalRange");
    public static string RemoveGoal => GetString("RemoveGoal");
    public static string Save => GetString("Save");
    public static string Increase => GetString("Increase");
    public static string Decrease => GetString("Decrease");
    public static string Calculating => GetString("Calculating");
    public static string ServerWaking => GetString("ServerWaking");
    public static string EmptyToday => GetString("EmptyToday");
    public static string EmptyDay => GetString("EmptyDay");
    public static string EmptyHint => GetString("EmptyHint");
    public static string Example1 => GetString("Example1");
    public static string Example2 => GetString("Example2");
    public static string Example3 => GetString("Example3");
    public static string LoadFailed => GetString("LoadFailed");
    public static string Retry => GetString("Retry");
    public static string PreviousDay => GetString("PreviousDay");
    public static string NextDay => GetString("NextDay");
    public static string Added => GetString("Added");
}