using CalorieTracker.Mobile.Resources.Strings;
using CalorieTracker.Shared;

namespace CalorieTracker.Mobile.Controls;

// Changes the amount of one food and shows the new portion and calories before saving. Closes with the typed text.
public partial class AmountPanel : ContentView
{
    private readonly BottomSheet _sheet;
    private readonly FoodItemDto _food;

    public AmountPanel(BottomSheet sheet, FoodItemDto food)
    {
        _sheet = sheet;
        _food = food;
        InitializeComponent();
        AmountEntry.Text = PortionHelper.Format(PortionHelper.Parse(food.Portion).Amount);
        UpdatePreview();
    }

    private void OnAmountChanged(object? sender, TextChangedEventArgs e) => UpdatePreview();

    private void UpdatePreview()
    {
        bool isValid = PortionHelper.TryScale(_food.Portion, AmountEntry.Text ?? string.Empty, out string portion, out double multiplier);
        PreviewLabel.Text = isValid ? $"{portion}: {_food.Calories * multiplier:N0} kcal" : AppResources.InvalidAmount;
        PreviewLabel.TextColor = Color.FromArgb(isValid ? "#1E63F0" : "#C2344F");
        SaveButton.IsEnabled = isValid;
    }

    private void OnLessClicked(object? sender, EventArgs e) => Step(-1);

    private void OnMoreClicked(object? sender, EventArgs e) => Step(+1);

    private void Step(int direction)
    {
        double amount = PortionHelper.Parse(AmountEntry.Text ?? string.Empty).Amount;
        // 250 g moves by 10, 6 pieces by 1, 1 portion by a half. Going down uses the step of the value below.
        double reference = direction < 0 ? amount - 0.01 : amount;
        double step = reference >= 20 ? 10 : reference >= 3 ? 1 : 0.5;
        AmountEntry.Text = PortionHelper.Format(Math.Max(0.5, amount + direction * step));
    }

    private void OnSaveClicked(object? sender, EventArgs e)
    {
        if (SaveButton.IsEnabled) _sheet.Close(AmountEntry.Text);
    }
}
