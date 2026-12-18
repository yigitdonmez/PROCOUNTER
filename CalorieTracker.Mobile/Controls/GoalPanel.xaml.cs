using System.Globalization;
using CalorieTracker.Mobile.Resources.Strings;

namespace CalorieTracker.Mobile.Controls;

// Sets the daily goal. Closes with the new goal, or with RemoveGoal.
public partial class GoalPanel : ContentView
{
    public static readonly DailyGoal RemoveGoal = new(0, 0, 0, 0);

    private readonly BottomSheet _sheet;
    private bool _isFilling;

    public GoalPanel(BottomSheet sheet, DailyGoal? current)
    {
        _sheet = sheet;
        InitializeComponent();
        RemoveButton.IsVisible = current != null;
        Fill(current ?? DailyGoal.FromCalories(2000), fillCalories: true);
    }

    private void Fill(DailyGoal goal, bool fillCalories)
    {
        _isFilling = true;
        if (fillCalories) CaloriesEntry.Text = ToText(goal.Calories);
        ProteinEntry.Text = ToText(goal.Protein);
        CarbsEntry.Text = ToText(goal.Carbs);
        FatEntry.Text = ToText(goal.Fat);
        _isFilling = false;
        Validate();
    }

    private void OnCaloriesChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isFilling) return;
        double calories = ToNumber(CaloriesEntry.Text);
        if (AreCaloriesValid(calories)) Fill(DailyGoal.FromCalories(calories), fillCalories: false);
        else Validate();
    }

    private void OnMacroChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_isFilling) Validate();
    }

    private void OnLessClicked(object? sender, EventArgs e) => Step(-50);

    private void OnMoreClicked(object? sender, EventArgs e) => Step(+50);

    private void Step(double change)
    {
        double calories = ToNumber(CaloriesEntry.Text);
        CaloriesEntry.Text = ToText(Math.Clamp(calories + change, DailyGoal.MinCalories, DailyGoal.MaxCalories));
    }

    private void Validate()
    {
        bool caloriesValid = AreCaloriesValid(ToNumber(CaloriesEntry.Text));
        bool macrosValid = new[] { ProteinEntry, CarbsEntry, FatEntry }
            .All(e => string.IsNullOrWhiteSpace(e.Text) || ToNumber(e.Text) is >= 0 and <= DailyGoal.MaxMacro);

        HintLabel.Text = !caloriesValid ? string.Format(AppResources.GoalRange, DailyGoal.MinCalories, DailyGoal.MaxCalories)
            : !macrosValid ? AppResources.InvalidAmount
            : AppResources.GoalHint;
        HintLabel.TextColor = Color.FromArgb(caloriesValid && macrosValid ? "#5A6887" : "#C2344F");
        SaveButton.IsEnabled = caloriesValid && macrosValid;
    }

    private void OnSaveClicked(object? sender, EventArgs e) => _sheet.Close(new DailyGoal(
        ToNumber(CaloriesEntry.Text),
        Math.Max(0, ToNumber(ProteinEntry.Text)),
        Math.Max(0, ToNumber(CarbsEntry.Text)),
        Math.Max(0, ToNumber(FatEntry.Text))));

    private void OnRemoveClicked(object? sender, EventArgs e) => _sheet.Close(RemoveGoal);

    private static bool AreCaloriesValid(double calories) => calories is >= DailyGoal.MinCalories and <= DailyGoal.MaxCalories;

    private static string ToText(double value) => value.ToString("0", CultureInfo.InvariantCulture);

    // Whole numbers only; anything else gives -1.
    private static double ToNumber(string? text) =>
        int.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : -1;
}
