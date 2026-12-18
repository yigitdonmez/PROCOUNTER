using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CalorieTracker.Shared;
using CalorieTracker.Mobile.Resources.Strings;
using System.Diagnostics;

namespace CalorieTracker.Mobile;

public partial class MainPage : ContentPage, INotifyPropertyChanged
{
    public ObservableCollection<FoodItemDto> FoodItems { get; set; } = new();

    private double _totalCalories;
    public double TotalCalories { get => _totalCalories; set { _totalCalories = value; OnPropertyChanged(); } }

    private double _totalProtein;
    public double TotalProtein { get => _totalProtein; set { _totalProtein = value; OnPropertyChanged(); } }

    private double _totalCarbs;
    public double TotalCarbs { get => _totalCarbs; set { _totalCarbs = value; OnPropertyChanged(); } }

    private double _totalFat;
    public double TotalFat { get => _totalFat; set { _totalFat = value; OnPropertyChanged(); } }

    private readonly HttpClient _httpClient;
    private readonly IHttpClientFactory _httpClientFactory;
    private DateTime _currentViewDate = DateTime.Today;
    private readonly EqualizerDrawable _equalizer = new();
    private IDispatcherTimer? _barsTimer;
    private long _lastBarsTick;
    private bool _barsWanted = false;
    private Color _currentGlowColor = Colors.Transparent;
    private int _dateChangeClickCount = 0;

    private static readonly SemaphoreSlim _tokenLock = new(1, 1);
    private CancellationTokenSource? _loadCts;
    private bool _isLoading = false;
    private int _pendingRequests = 0;
    private DateTime _today = DateTime.Today;
    private Window? _subscribedWindow;

    public MainPage(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;

        string savedLanguage = Preferences.Default.Get("AppLanguage", "en");
        var culture = new CultureInfo(savedLanguage);
        
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        
        AppResources.Culture = culture;

        InitializeComponent();
        BindingContext = this;
        _httpClient = httpClientFactory.CreateClient("CalorieApi");

        MainDatePicker.MaximumDate = DateTime.Today;

        BarsView.Drawable = _equalizer;
    }
    
    private async Task<string> GetOrCreateTokenAsync()
    {
        // One caller at a time: two parallel first requests would create two users and lose one's records.
        await _tokenLock.WaitAsync();
        try
        {
            var existingToken = await SecureStorage.Default.GetAsync("auth_token");
            if (!string.IsNullOrEmpty(existingToken)) return existingToken;

            var response = await _httpClient.PostAsync($"/api/token", null);
            response.EnsureSuccessStatusCode();

            var authResult = await response.Content.ReadFromJsonAsync<AuthResponseDto>();
            if(authResult != null && !string.IsNullOrEmpty(authResult.Token))
            {
                 await SecureStorage.Default.SetAsync("auth_token", authResult.Token);
                 return authResult.Token;
            }
            return string.Empty;
        }
        finally
        {
            _tokenLock.Release();
        }
    }
    
    private async Task EnsureAuthorizedClient()
    {
        var token = await GetOrCreateTokenAsync();
        if(!string.IsNullOrEmpty(token))
        {
             _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    }

    // Runs a server change and reports any failure to the user. The list must only be updated when this returns true.
    private async Task<bool> TrySendAsync(Func<Task> send)
    {
        Exception? error = null;
        ChangePendingRequests(+1);
        try
        {
            await EnsureAuthorizedClient();
            await send();
        }
        catch (Exception ex)
        {
            error = ex;
        }
        finally
        {
            ChangePendingRequests(-1);
        }

        if (error == null) return true;
        await ShowErrorAsync(error);
        return false;
    }

    private void ChangePendingRequests(int change)
    {
        _pendingRequests += change;
        BusyIndicator.IsRunning = BusyIndicator.IsVisible = _pendingRequests > 0;
    }

    private async Task ShowErrorAsync(Exception error)
    {
        switch (error)
        {
            case HttpRequestException { StatusCode: HttpStatusCode.Unauthorized }:
                await OfferNewSessionAsync();
                break;
            case HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests }:
                await DisplayAlertAsync(AppResources.ApiError, AppResources.TooManyRequests, AppResources.Ok);
                break;
            case HttpRequestException { StatusCode: HttpStatusCode.BadRequest }:
                await DisplayAlertAsync(AppResources.ApiError, AppResources.EntryRejected, AppResources.Ok);
                break;
            case HttpRequestException { StatusCode: { } code }:
                await DisplayAlertAsync(AppResources.ApiError, $"{AppResources.ServerError}\n{AppResources.Code}: {(int)code}", AppResources.Ok);
                break;
            case HttpRequestException or OperationCanceledException:
                await DisplayAlertAsync(AppResources.ConnectionError, AppResources.ServerUnreachable, AppResources.Ok);
                break;
            default:
                await DisplayAlertAsync(AppResources.DataError, error.Message, AppResources.Ok);
                break;
        }
    }

    // The server rejected both the token and its renewal. The token is the only key to the user's records,
    // so it is never dropped without asking.
    private async Task OfferNewSessionAsync()
    {
        bool startNew = await DisplayAlertAsync(AppResources.SessionInvalid, AppResources.SessionInvalidMessage, AppResources.StartNewSession, AppResources.Cancel);
        if (!startNew) return;

        SecureStorage.Default.Remove("auth_token");
        await LoadFoodsForDate(_currentViewDate);
    }

    private async void OnSettingsClicked(object? sender, EventArgs e)
    {
        string settingsAction = await DisplayActionSheetAsync(AppResources.Settings, AppResources.Cancel, null, AppResources.Language);

        if (settingsAction == AppResources.Language)
        {
            string langAction = await DisplayActionSheetAsync(AppResources.Language, AppResources.Cancel, null, "English", "Türkçe");

            if (langAction == "English" || langAction == "Türkçe")
            {
                string newLang = langAction == "English" ? "en" : "tr";
                
                if (Preferences.Default.Get("AppLanguage", "en") != newLang)
                {
                    Preferences.Default.Set("AppLanguage", newLang);
                    
                    if (Application.Current?.Windows.Count > 0)
                    {
                        Application.Current.Windows[0].Page = new MainPage(_httpClientFactory);
                    }
                }
            }
        }
    }

    private async void OnSortClicked(object? sender, EventArgs e)
    {
        if (FoodItems.Count == 0) return;

        string action = await DisplayActionSheetAsync(AppResources.SortCriteria, AppResources.Cancel, null, 
            AppResources.ByMeal, AppResources.ByCalorieDesc, AppResources.ByProteinDesc, AppResources.ByCarbsDesc, AppResources.ByFatDesc, AppResources.ByName);

        if (action == AppResources.Cancel || string.IsNullOrEmpty(action)) return;

        List<FoodItemDto> sortedList = new();

        if (action == AppResources.ByMeal) sortedList = FoodItems.OrderBy(f => f.MealType).ToList();
        else if (action == AppResources.ByCalorieDesc) sortedList = FoodItems.OrderByDescending(f => f.Calories).ToList();
        else if (action == AppResources.ByProteinDesc) sortedList = FoodItems.OrderByDescending(f => f.ProteinGrams).ToList();
        else if (action == AppResources.ByCarbsDesc) sortedList = FoodItems.OrderByDescending(f => f.CarbsGrams).ToList();
        else if (action == AppResources.ByFatDesc) sortedList = FoodItems.OrderByDescending(f => f.FatGrams).ToList();
        else if (action == AppResources.ByName) sortedList = FoodItems.OrderBy(f => f.FoodName).ToList();

        FoodItems.Clear();
        foreach (var item in sortedList) FoodItems.Add(item);
    }

    private async void OnAddFoodClicked(object? sender, EventArgs e)
    {
        string userInput = FoodInput.Text;
        if (string.IsNullOrWhiteSpace(userInput)) return;

        AddButton.IsEnabled = false;
        try
        {
            if (MoveToNewDayIfNeeded()) await ChangeDateAsync(_currentViewDate);

            DateTime targetDate = _currentViewDate;
            List<FoodItemDto>? returnedFoods = null;

            bool sent = await TrySendAsync(async () =>
            {
                string dateQuery = targetDate.ToString("yyyy-MM-dd");
                var response = await _httpClient.PostAsJsonAsync($"/api/analyze-food?date={dateQuery}", userInput);
                response.EnsureSuccessStatusCode();
                returnedFoods = await response.Content.ReadFromJsonAsync<List<FoodItemDto>>();
            });
            if (!sent) return;

            if (returnedFoods == null || returnedFoods.Count == 0)
            {
                await DisplayAlertAsync(AppResources.FoodNotRecognized, AppResources.FoodNotRecognizedMessage, AppResources.Ok);
                return;
            }

            if (FoodInput.Text == userInput) FoodInput.Text = string.Empty;

            // The user may have moved to another day while waiting; the food is saved and will show on its own day.
            if (targetDate != _currentViewDate) return;

            if (_isLoading)
            {
                await LoadFoodsForDate(_currentViewDate);
                return;
            }

            foreach (var food in returnedFoods)
                if (FoodItems.All(f => f.Id != food.Id)) FoodItems.Add(food);
            RecalculateTotals();
        }
        finally
        {
            AddButton.IsEnabled = true;
        }
    }

    // Looks the item up by Id, because the list may have been reloaded while the request was running.
    private void ReplaceFood(FoodItemDto updatedFood)
    {
        var existing = FoodItems.FirstOrDefault(f => f.Id == updatedFood.Id);
        if (existing == null) return;

        FoodItems[FoodItems.IndexOf(existing)] = updatedFood;
        RecalculateTotals();
    }

    private Task<bool> UpdateFoodAsync(FoodItemDto updatedFood) => TrySendAsync(async () =>
    {
        var response = await _httpClient.PutAsJsonAsync($"/api/update-food/{updatedFood.Id}", updatedFood);
        response.EnsureSuccessStatusCode();
    });

    private void RecalculateTotals()
    {
        TotalCalories = FoodItems.Sum(f => f.Calories);
        TotalProtein = FoodItems.Sum(f => f.ProteinGrams);
        TotalCarbs = FoodItems.Sum(f => f.CarbsGrams);
        TotalFat = FoodItems.Sum(f => f.FatGrams);
        UpdateDynamicEffects(TotalCalories);
    }

    private async void OnFoodItemSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is not FoodItemDto selectedFood) return;

        string action = await DisplayActionSheetAsync(string.Format(AppResources.ActionsFor, selectedFood.FoodName), AppResources.Cancel, AppResources.Delete, AppResources.AdjustWeight, AppResources.ChangeMeal);

        if (action == AppResources.Delete)
        {
            bool deleted = await TrySendAsync(async () =>
            {
                var response = await _httpClient.DeleteAsync($"/api/delete-food/{selectedFood.Id}");
                // Not found means it is already gone, for example after a retry.
                if (response.StatusCode != HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
            });

            if (deleted && FoodItems.FirstOrDefault(f => f.Id == selectedFood.Id) is { } existing)
            {
                FoodItems.Remove(existing);
                RecalculateTotals();
            }
        }
        else if (action == AppResources.AdjustWeight)
        {
            var (currentAmount, unit) = PortionHelper.Parse(selectedFood.Portion);

            string result = await DisplayPromptAsync(AppResources.AdjustWeight, $"{AppResources.Current}: {selectedFood.Portion}\n{AppResources.EnterNewAmount} ({unit}):", initialValue: PortionHelper.Format(currentAmount));

            if (string.IsNullOrWhiteSpace(result))
            {
                // Cancelled
            }
            else if (!PortionHelper.TryScale(selectedFood.Portion, result, out string newPortion, out double multiplier))
            {
                await DisplayAlertAsync(AppResources.AdjustWeight, AppResources.InvalidAmount, AppResources.Ok);
            }
            else
            {
                var updatedFood = new FoodItemDto
                {
                    Id = selectedFood.Id,
                    ConsumedDate = selectedFood.ConsumedDate,
                    OriginalQuery = selectedFood.OriginalQuery,
                    FoodName = selectedFood.FoodName,
                    IsFound = selectedFood.IsFound,
                    MealType = selectedFood.MealType,
                    Portion = newPortion,
                    Calories = Math.Round(selectedFood.Calories * multiplier, 2),
                    ProteinGrams = Math.Round(selectedFood.ProteinGrams * multiplier, 2),
                    CarbsGrams = Math.Round(selectedFood.CarbsGrams * multiplier, 2),
                    FatGrams = Math.Round(selectedFood.FatGrams * multiplier, 2)
                };

                if (await UpdateFoodAsync(updatedFood)) ReplaceFood(updatedFood);
            }
        }
        else if (action == AppResources.ChangeMeal)
        {
            string mealAction = await DisplayActionSheetAsync(AppResources.SelectMeal, AppResources.Cancel, null, 
                AppResources.Morning, AppResources.Noon, AppResources.Evening, AppResources.Snack, AppResources.UnknownMeal);
            
            if (mealAction != AppResources.Cancel && !string.IsNullOrEmpty(mealAction))
            {
                MealType parsedType = MealType.BilinmeyenOgun;
                if (mealAction == AppResources.Morning) parsedType = MealType.Sabah;
                else if (mealAction == AppResources.Noon) parsedType = MealType.Ogle;
                else if (mealAction == AppResources.Evening) parsedType = MealType.Aksam;
                else if (mealAction == AppResources.Snack) parsedType = MealType.AraOgun;

                var updatedFood = new FoodItemDto
                {
                    Id = selectedFood.Id,
                    ConsumedDate = selectedFood.ConsumedDate,
                    OriginalQuery = selectedFood.OriginalQuery,
                    FoodName = selectedFood.FoodName,
                    IsFound = selectedFood.IsFound,
                    Portion = selectedFood.Portion,
                    Calories = selectedFood.Calories,
                    ProteinGrams = selectedFood.ProteinGrams,
                    CarbsGrams = selectedFood.CarbsGrams,
                    FatGrams = selectedFood.FatGrams,
                    MealType = parsedType
                };

                if (await UpdateFoodAsync(updatedFood)) ReplaceFood(updatedFood);
            }
        }

        if (sender is CollectionView collectionView) collectionView.SelectedItem = null;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _subscribedWindow = Window;
        if (_subscribedWindow != null) _subscribedWindow.Resumed += OnWindowResumed;

        UpdateDynamicEffects(TotalCalories);
        MoveToNewDayIfNeeded();
        await LoadFoodsForDate(_currentViewDate);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (_subscribedWindow != null) _subscribedWindow.Resumed -= OnWindowResumed;
        _subscribedWindow = null;

        _loadCts?.Cancel();
        _barsWanted = false;
        StopBars();
    }

    private async void OnWindowResumed(object? sender, EventArgs e)
    {
        if (MoveToNewDayIfNeeded()) await ChangeDateAsync(_currentViewDate);
        else UpdateDateUI();
    }

    // Returns true when midnight has passed while "today" was on screen, so the view has to follow to the new day.
    private bool MoveToNewDayIfNeeded()
    {
        if (_today == DateTime.Today) return false;

        bool wasViewingToday = _currentViewDate == _today;
        _today = DateTime.Today;
        MainDatePicker.MaximumDate = _today;
        if (wasViewingToday) _currentViewDate = _today;
        return wasViewingToday;
    }

    private async Task LoadFoodsForDate(DateTime targetDate)
    {
        // Only the latest request may fill the list; otherwise a late answer mixes two days.
        _loadCts?.Cancel();
        var loadCts = _loadCts = new CancellationTokenSource();

        UpdateDateUI();
        FoodItems.Clear();
        RecalculateTotals();

        Exception? error = null;
        _isLoading = true;
        ChangePendingRequests(+1);
        try
        {
            await EnsureAuthorizedClient();
            string dateString = targetDate.ToString("yyyy-MM-dd");
            var savedFoods = await _httpClient.GetFromJsonAsync<List<FoodItemDto>>($"/api/get-foods/{dateString}", loadCts.Token);
            if (loadCts.IsCancellationRequested) return;

            FoodItems.Clear();
            foreach (var food in savedFoods ?? new()) FoodItems.Add(food);
            RecalculateTotals();
        }
        catch (Exception ex)
        {
            if (!loadCts.IsCancellationRequested) error = ex;
        }
        finally
        {
            if (_loadCts == loadCts) _isLoading = false;
            ChangePendingRequests(-1);
        }

        if (error != null) await ShowErrorAsync(error);
    }

    private void UpdateDateUI()
    {
        bool canGoBack = true; 
        PrevDayButton.IsEnabled = canGoBack;
        PrevDayButton.TextColor = canGoBack ? Color.FromArgb("#1E63F0") : Color.FromArgb("#444444");
        
        bool canGoForward = _currentViewDate < DateTime.Today;
        NextDayButton.IsEnabled = canGoForward;
        NextDayButton.TextColor = canGoForward ? Color.FromArgb("#1E63F0") : Color.FromArgb("#444444");
        if (_currentViewDate == DateTime.Today) DateLabel.Text = AppResources.Today;
        else if (_currentViewDate == DateTime.Today.AddDays(-1)) DateLabel.Text = AppResources.Yesterday;
        else DateLabel.Text = _currentViewDate.ToString("dd MMMM dddd").ToUpper();
    }

    private async void OnPrevDayClicked(object? sender, EventArgs e)
    {
        MoveToNewDayIfNeeded();
        await ChangeDateAsync(_currentViewDate.AddDays(-1), waitForMoreClicks: true);
    }

    private async void OnNextDayClicked(object? sender, EventArgs e)
    {
        MoveToNewDayIfNeeded();
        if (_currentViewDate.Date >= DateTime.Today) return;
        await ChangeDateAsync(_currentViewDate.AddDays(1), waitForMoreClicks: true);
    }

    private async Task ChangeDateAsync(DateTime newDate, bool waitForMoreClicks = false)
    {
        _currentViewDate = newDate.Date;
        MainDatePicker.Date = _currentViewDate;

        // Leave the old day right away, so its records are never shown or edited under the new date.
        _loadCts?.Cancel();
        UpdateDateUI();
        FoodItems.Clear();
        RecalculateTotals();

        var currentClick = ++_dateChangeClickCount;
        if (waitForMoreClicks) await Task.Delay(300);
        if (currentClick == _dateChangeClickCount) await LoadFoodsForDate(_currentViewDate);
    }

    private void UpdateDynamicEffects(double totalCalories)
    {
        if (totalCalories < 500)
        {
            _barsWanted = false;
            _ = HideBarsAsync();
            return;
        }

        _barsWanted = true;
        _equalizer.Level = GetBarLevel(totalCalories);
        AnimateColorTransition(GetTargetGlowColor(totalCalories));

        // Always restart the fade-in: it also cancels a fade-out that has only just begun.
        _ = BarsView.FadeToAsync(1, 600, Easing.CubicOut);
        StartBars();
    }

    private double GetBarLevel(double calories)
    {
        if (calories < 500) return 0;
        double t = Math.Clamp((calories - 500) / 2500.0, 0, 1);
        return 0.30 + 0.70 * t;
    }

    private Color GetTargetGlowColor(double calories)
    {
        if (calories < 500) return Colors.Transparent;
        if (calories >= 500 && calories <= 1000) return Color.FromArgb("#00FF00"); 
        if (calories > 1000 && calories <= 2000) return LerpColor(Color.FromArgb("#00FF00"), Color.FromArgb("#FFFF00"), (calories - 1000) / 1000.0);
        if (calories > 2000 && calories <= 3000) return LerpColor(Color.FromArgb("#FFFF00"), Color.FromArgb("#FF0000"), (calories - 2000) / 1000.0);
        return Color.FromArgb("#FF0000"); 
    }

    private Color LerpColor(Color start, Color end, double fraction)
    {
        var r = start.Red + (end.Red - start.Red) * fraction;
        var g = start.Green + (end.Green - start.Green) * fraction;
        var b = start.Blue + (end.Blue - start.Blue) * fraction;
        return Color.FromRgba(r, g, b, 1.0);
    }

    private void AnimateColorTransition(Color targetColor)
    {
        if (_currentGlowColor == targetColor) return;
        var startColor = _currentGlowColor.Alpha == 0 ? targetColor : _currentGlowColor;
        this.AbortAnimation("GlowColorAnim");

        var animation = new Animation(v =>
        {
            var r = startColor.Red + (targetColor.Red - startColor.Red) * v;
            var g = startColor.Green + (targetColor.Green - startColor.Green) * v;
            var b = startColor.Blue + (targetColor.Blue - startColor.Blue) * v;

            _currentGlowColor = Color.FromRgba(r, g, b, 1.0);
            _equalizer.BarColor = _currentGlowColor;
        }, 0, 1);

        animation.Commit(this, "GlowColorAnim", 16, 800, Easing.CubicOut);
    }

    private void StartBars()
    {
        if (_barsTimer == null)
        {
            _barsTimer = Dispatcher.CreateTimer();
            _barsTimer.Interval = TimeSpan.FromMilliseconds(40);   // ~25 fps
            _barsTimer.Tick += (s, e) =>
            {
                long now = Stopwatch.GetTimestamp();
                float dt = (float)((now - _lastBarsTick) / (double)Stopwatch.Frequency);
                _lastBarsTick = now;

                _equalizer.Tick(Math.Min(dt, 0.1f));
                BarsView.Invalidate();
            };
        }

        if (_barsTimer.IsRunning) return;
        _lastBarsTick = Stopwatch.GetTimestamp();
        _barsTimer.Start();
    }

    private void StopBars() => _barsTimer?.Stop();

    private async Task HideBarsAsync()
    {
        await BarsView.FadeToAsync(0, 600, Easing.CubicOut);
        if (!_barsWanted) StopBars();
    }

    private async void OnDateSelected(object? sender, DateChangedEventArgs e)
    {
        if (!e.NewDate.HasValue || _currentViewDate.Date == e.NewDate.Value.Date) return;
        await ChangeDateAsync(e.NewDate.Value);
    }
}