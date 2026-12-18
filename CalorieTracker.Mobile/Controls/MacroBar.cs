namespace CalorieTracker.Mobile.Controls;

// Name, amount and a straight progress bar for one macro in the summary card.
public class MacroBar : ContentView
{
    private readonly Label _name = new() { FontFamily = "BarlowMedium", FontSize = 14, FontAutoScalingEnabled = false, LineBreakMode = LineBreakMode.TailTruncation, TextColor = Colors.White, VerticalOptions = LayoutOptions.End };
    private readonly Label _amount = new() { FontFamily = "BarlowSemiBold", FontSize = 14, FontAutoScalingEnabled = false, TextColor = Colors.White, VerticalOptions = LayoutOptions.End };
    private readonly FillBar _bar = new(isVertical: false) { BackgroundColor = Color.FromArgb("#8C071A4A"), HeightRequest = 6 };

    public string Title { get => _name.Text; set => _name.Text = value; }
    public Color BarColor { get => _bar.FillColor; set => _bar.FillColor = value; }

    public MacroBar()
    {
        var grid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            RowSpacing = 3
        };
        grid.Add(_name, 0, 0);
        grid.Add(_amount, 1, 0);
        grid.Add(_bar, 0, 1);
        Grid.SetColumnSpan(_bar, 2);
        Content = grid;
    }

    public void Update(double grams, double goal)
    {
        _amount.Text = goal > 0 ? $"{grams:N0} / {goal:N0} g" : $"{grams:N0} g";
        _bar.IsVisible = goal > 0;
        _bar.AnimateTo(goal > 0 ? grams / goal : 0);
    }
}
