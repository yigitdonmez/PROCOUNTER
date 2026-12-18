using System.Globalization;

namespace CalorieTracker.Mobile.Controls;

// Seven days, Monday to Sunday. Each day fills up like a small tank towards the calorie goal.
public class WeekStrip : ContentView
{
    private static readonly Color Ink = Color.FromArgb("#0F1B3D");
    private static readonly Color Muted = Color.FromArgb("#5A6887");
    private static readonly Color Border = Color.FromArgb("#CFDCF5");
    private static readonly Color Selected = Color.FromArgb("#0B2E7A");

    private readonly Day[] _days = new Day[7];
    private readonly Grid _grid = new() { ColumnSpacing = 5 };

    public event EventHandler<DateTime>? DaySelected;

    public DateTime FirstDay { get; private set; }

    public WeekStrip()
    {
        for (int i = 0; i < _days.Length; i++)
        {
            var day = _days[i] = new Day();
            _grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            _grid.Add(day.View, i, 0);
            day.Tap.Clicked += (_, _) => DaySelected?.Invoke(this, day.Date);
        }
        Content = _grid;
    }

    public static DateTime FirstDayOfWeek(DateTime date) => date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    public void Update(DateTime selected, IReadOnlyDictionary<DateTime, double> calories, double goal)
    {
        var firstDay = FirstDayOfWeek(selected);
        if (FirstDay != default && firstDay != FirstDay) SlideIn(fromRight: firstDay > FirstDay);
        FirstDay = firstDay;

        for (int i = 0; i < _days.Length; i++)
        {
            var day = _days[i];
            day.Date = firstDay.AddDays(i);
            bool isSelected = day.Date == selected.Date;
            bool isFuture = day.Date > DateTime.Today;
            calories.TryGetValue(day.Date, out double kcal);

            day.Name.Text = day.Date.ToString("ddd", CultureInfo.CurrentCulture);
            day.Number.Text = day.Date.Day.ToString(CultureInfo.CurrentCulture);
            day.Name.TextColor = isSelected ? Colors.White : Muted;
            day.Number.TextColor = isSelected ? Colors.White : Ink;
            day.View.BackgroundColor = isSelected ? Selected : Colors.White;
            day.View.Stroke = isSelected ? Selected : Border;
            day.View.Opacity = isFuture ? 0.45 : 1;
            // Hidden, not disabled: a disabled button gets the default gray background and covers the day.
            day.Tap.IsVisible = !isFuture;
            SemanticProperties.SetDescription(day.Tap, $"{day.Date:D}, {kcal:N0} kcal");

            // Without a goal there is nothing to measure against, so a low fill only marks days that have records.
            double fill = kcal <= 0 ? 0 : goal > 0 ? Math.Min(kcal / goal, 1) : 0.15;
            day.Fill.FillColor = (isSelected, kcal > goal * 1.05 && goal > 0) switch
            {
                (true, true) => Color.FromArgb("#C2344F"),
                (true, false) => Color.FromArgb("#1E63F0"),
                (false, true) => Color.FromArgb("#FFD3D0"),
                (false, false) => Color.FromArgb("#DCCBFF")
            };
            day.Fill.AnimateTo(fill);
        }
    }

    private void SlideIn(bool fromRight)
    {
        _grid.TranslationX = fromRight ? 48 : -48;
        _grid.Opacity = 0.2;
        _ = _grid.TranslateToAsync(0, 0, 240, Easing.CubicOut);
        _ = _grid.FadeToAsync(1, 240);
    }

    private class Day
    {
        public DateTime Date;
        public readonly Label Name = new() { FontFamily = "BarlowMedium", FontSize = 12, HorizontalOptions = LayoutOptions.Center };
        public readonly Label Number = new() { FontFamily = "BarlowCondensedBold", FontSize = 20, HorizontalOptions = LayoutOptions.Center };
        public readonly FillBar Fill = new(isVertical: true);
        // Invisible button over the cell: gives keyboard focus, screen reader support and the platform's press effect.
        public readonly Button Tap = new() { BackgroundColor = Colors.Transparent, CornerRadius = 4, Padding = 0, MinimumWidthRequest = 0 };
        public readonly Border View;

        public Day()
        {
            var text = new VerticalStackLayout { Spacing = -2, VerticalOptions = LayoutOptions.Center, InputTransparent = true, Children = { Name, Number } };
            View = new Border
            {
                HeightRequest = 52,
                Padding = 0,
                StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 4 },
                Content = new Grid { Children = { Fill, text, Tap } }
            };
        }
    }
}
