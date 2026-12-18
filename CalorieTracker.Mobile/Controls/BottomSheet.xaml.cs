using CalorieTracker.Mobile.Resources.Strings;

namespace CalorieTracker.Mobile.Controls;

public record SheetOption(string Text, bool IsDestructive = false, bool IsSelected = false)
{
    public Color TextColor => Color.FromArgb(IsDestructive ? "#C2344F" : "#0F1B3D");
}

// Every choice, question and message of the app slides up from the bottom in this one sheet.
public partial class BottomSheet : ContentView
{
    private const uint OpenMs = 280;
    private const uint CloseMs = 190;
    private const double ScrimOpacity = 0.55;

    // A message that arrives while another sheet is open waits for its turn.
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private TaskCompletionSource<object?>? _result;

    public BottomSheet()
    {
        InitializeComponent();
    }

    public bool IsOpen => _result != null;

    // Returns the text of the chosen option, or null when the sheet is dismissed.
    public async Task<string?> PickAsync(string title, string? message, params SheetOption[] options) =>
        await ShowAsync(title, message, options, null) as string;

    public async Task<bool> ConfirmAsync(string title, string message, string accept, string cancel) =>
        await PickAsync(title, message, new(accept, IsDestructive: true), new(cancel)) == accept;

    public Task ShowMessageAsync(string title, string message) =>
        PickAsync(title, message, new SheetOption(AppResources.Ok));

    // The panel ends the sheet itself by calling Close with its result.
    public async Task<T?> ShowPanelAsync<T>(string title, string? message, View panel) where T : class =>
        await ShowAsync(title, message, Array.Empty<SheetOption>(), panel) as T;

    public void Close(object? result = null) => _result?.TrySetResult(result);

    private async Task<object?> ShowAsync(string title, string? message, SheetOption[] options, View? panel)
    {
        await _oneAtATime.WaitAsync();
        try
        {
            TitleLabel.Text = title;
            MessageLabel.Text = message;
            MessageLabel.IsVisible = !string.IsNullOrEmpty(message);
            BindableLayout.SetItemsSource(OptionList, options);
            PanelHost.Content = panel;
            PanelHost.IsVisible = panel != null;

            var result = _result = new TaskCompletionSource<object?>();
            await SlideUpAsync();
            object? value = await result.Task;
            _result = null;
            await SlideDownAsync();
            return value;
        }
        finally
        {
            _result = null;
            PanelHost.Content = null;
            _oneAtATime.Release();
        }
    }

    private async Task SlideUpAsync()
    {
        // Laid out below the screen first, because its height is only known after that.
        Scrim.Opacity = 0;
        Panel.TranslationY = 4000;
        IsVisible = true;
        await Task.Delay(40);

        Panel.TranslationY = Panel.Height;
        _ = Scrim.FadeToAsync(ScrimOpacity, OpenMs);
        await Panel.TranslateToAsync(0, 0, OpenMs, Easing.CubicOut);
    }

    private async Task SlideDownAsync()
    {
        _ = Scrim.FadeToAsync(0, CloseMs);
        await Panel.TranslateToAsync(0, Panel.Height, CloseMs, Easing.CubicIn);
        IsVisible = false;
    }

    private void OnOptionClicked(object? sender, EventArgs e) => Close(((sender as Button)?.BindingContext as SheetOption)?.Text);

    private void OnScrimTapped(object? sender, TappedEventArgs e) => Close();

    private void OnPanUpdated(object? sender, PanUpdatedEventArgs e)
    {
        if (!IsOpen) return;
        switch (e.StatusType)
        {
            case GestureStatus.Running:
                // Android measures the drag from the moving panel, the other platforms from the screen.
                double y = DeviceInfo.Platform == DevicePlatform.Android ? Panel.TranslationY + e.TotalY : e.TotalY;
                Panel.TranslationY = Math.Max(0, y);
                break;
            case GestureStatus.Completed or GestureStatus.Canceled:
                if (Panel.TranslationY > Math.Min(120, Panel.Height / 3)) Close();
                else _ = Panel.TranslateToAsync(0, 0, 160, Easing.CubicOut);
                break;
        }
    }
}
