using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CalorieTracker.Shared;
using CalorieTracker.Mobile.Controls;
using CalorieTracker.Mobile.Resources.Strings;
using System.Diagnostics;

namespace CalorieTracker.Mobile;

public partial class MainPage : ContentPage
{
    private readonly List<FoodItemDto> _foods = new();

    private readonly HttpClient _httpClient;
    private readonly IHttpClientFactory _httpClientFactory;
    private DateTime _currentViewDate = DateTime.Today;
    private readonly WaveDrawable _wave = new();
    private readonly GoalRingDrawable _ring = new();
    private IDispatcherTimer? _waveTimer;
    private long _lastWaveTick;
    private DailyGoal? _goal = DailyGoal.Load();
    private double _shownCalories = 0;
    private string _sortBy = string.Empty;
    private readonly Dictionary<DateTime, double> _dayCalories = new();
    private readonly HashSet<DateTime> _loadedWeeks = new();
    private readonly HashSet<int> _newFoodIds = new();
    private bool _isDayLoaded = false;
    private bool _loadFailed = false;
    private DateTime? _pendingDate;
    private int _noticeId = 0;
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
        _httpClient = httpClientFactory.CreateClient("CalorieApi");

        MainDatePicker.MaximumDate = DateTime.Today;

        WaveView.Drawable = _wave;
        RingView.Drawable = _ring;
        _sortBy = AppResources.ByMeal;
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
    private async Task<bool> TrySendAsync(Func<Task> send, Action? finished = null)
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
            finished?.Invoke();
        }

        if (error == null) return true;
        await ShowErrorAsync(error);
        return false;
    }

    private void ChangePendingRequests(int change)
    {
        _pendingRequests += change;
        // The food being added has its own progress row.
        BusyIndicator.IsRunning = BusyIndicator.IsVisible = _pendingRequests > (_pendingDate == _currentViewDate ? 1 : 0);
    }

    private async Task ShowErrorAsync(Exception error)
    {
        switch (error)
        {
            case HttpRequestException { StatusCode: HttpStatusCode.Unauthorized }:
                await OfferNewSessionAsync();
                break;
            case HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests }:
                await Sheet.ShowMessageAsync(AppResources.ApiError, AppResources.TooManyRequests);
                break;
            case HttpRequestException { StatusCode: HttpStatusCode.BadRequest }:
                await Sheet.ShowMessageAsync(AppResources.ApiError, AppResources.EntryRejected);
                break;
            case HttpRequestException { StatusCode: { } code }:
                await Sheet.ShowMessageAsync(AppResources.ApiError, $"{AppResources.ServerError}\n{AppResources.Code}: {(int)code}");
                break;
            case HttpRequestException or OperationCanceledException or IOException or WebException:
#if ANDROID
            // Android reports a dropped connection with its own exception type.
            case Java.IO.IOException:
#endif
                await Sheet.ShowMessageAsync(AppResources.ConnectionError, AppResources.ServerUnreachable);
                break;
            default:
                await Sheet.ShowMessageAsync(AppResources.DataError, error.Message);
                break;
        }
    }

    // The server rejected both the token and its renewal. The token is the only key to the user's records,
    // so it is never dropped without asking.
    private async Task OfferNewSessionAsync()
    {
        bool startNew = await Sheet.ConfirmAsync(AppResources.SessionInvalid, AppResources.SessionInvalidMessage, AppResources.StartNewSession, AppResources.Cancel);
        if (!startNew) return;

        SecureStorage.Default.Remove("auth_token");
        _dayCalories.Clear();
        _loadedWeeks.Clear();
        await LoadFoodsForDate(_currentViewDate);
    }

    private async void OnSettingsClicked(object? sender, EventArgs e)
    {
        string? action = await Sheet.PickAsync(AppResources.Settings, null, new(AppResources.DailyGoal), new(AppResources.Language));

        if (action == AppResources.DailyGoal) await EditGoalAsync();
        else if (action == AppResources.Language) await ChooseLanguageAsync();
    }

    private async Task ChooseLanguageAsync()
    {
        string currentLang = Preferences.Default.Get("AppLanguage", "en");
        string? choice = await Sheet.PickAsync(AppResources.Language, null,
            new("English", IsSelected: currentLang == "en"), new("Türkçe", IsSelected: currentLang == "tr"));
        if (choice == null) return;

        string newLang = choice == "English" ? "en" : "tr";
        if (newLang == currentLang) return;

        Preferences.Default.Set("AppLanguage", newLang);
        // Dispatched, because a culture that is set inside an async method is undone when that method pauses or ends.
        Dispatcher.Dispatch(() =>
        {
            if (Application.Current?.Windows.Count > 0) Application.Current.Windows[0].Page = new MainPage(_httpClientFactory);
        });
    }

    private async void OnGoalClicked(object? sender, EventArgs e) => await EditGoalAsync();

    private async Task EditGoalAsync()
    {
        if (Sheet.IsOpen) return;
        var goal = await Sheet.ShowPanelAsync<DailyGoal>(AppResources.DailyGoal, null, new GoalPanel(Sheet, _goal));
        if (goal == null) return;

        if (goal == GoalPanel.RemoveGoal)
        {
            DailyGoal.Clear();
            _goal = null;
        }
        else
        {
            goal.Save();
            _goal = goal;
        }
        UpdateSummary();
        UpdateWeek();
    }

    private async void OnSortClicked(object? sender, EventArgs e)
    {
        var options = new[] { AppResources.ByMeal, AppResources.ByCalorieDesc, AppResources.ByProteinDesc, AppResources.ByCarbsDesc, AppResources.ByFatDesc, AppResources.ByName };
        string? choice = await Sheet.PickAsync(AppResources.SortCriteria, null, options.Select(o => new SheetOption(o, IsSelected: o == _sortBy)).ToArray());
        if (choice == null) return;

        _sortBy = choice;
        ShowFoods();
    }

    private IEnumerable<FoodItemDto> SortFoods()
    {
        if (_sortBy == AppResources.ByCalorieDesc) return _foods.OrderByDescending(f => f.Calories);
        if (_sortBy == AppResources.ByProteinDesc) return _foods.OrderByDescending(f => f.ProteinGrams);
        if (_sortBy == AppResources.ByCarbsDesc) return _foods.OrderByDescending(f => f.CarbsGrams);
        if (_sortBy == AppResources.ByFatDesc) return _foods.OrderByDescending(f => f.FatGrams);
        if (_sortBy == AppResources.ByName) return _foods.OrderBy(f => f.FoodName);
        return _foods.OrderBy(f => f.MealType).ThenBy(f => f.Id);
    }

    // Draws the list from _foods. Call it after every change of the list, the sort order or the state of the day.
    private void ShowFoods()
    {
        // Sorted by meal, every meal has its own panel. Any other order is one panel without a title.
        bool isByMeal = _sortBy == AppResources.ByMeal;
        var groups = SortFoods()
            .GroupBy(f => isByMeal ? f.MealType : (MealType?)null)
            .Select(g => new MealGroup(g.Key, g.Select((f, i) => new FoodRow(f, _newFoodIds.Contains(f.Id), IsFirst: i == 0)).ToList()))
            .ToList();
        _newFoodIds.Clear();
        BindableLayout.SetItemsSource(MealList, groups);

        bool isPending = _pendingDate == _currentViewDate;
        PendingRow.IsVisible = isPending;
        ListHeader.IsVisible = _foods.Count > 0;
        SortLabel.Text = _sortBy;

        EmptyView.IsVisible = _foods.Count == 0 && !isPending && (_isDayLoaded || _loadFailed);
        EmptyTitle.Text = _loadFailed ? AppResources.LoadFailed : _currentViewDate == DateTime.Today ? AppResources.EmptyToday : AppResources.EmptyDay;
        EmptyExamples.IsVisible = !_loadFailed;
        RetryButton.IsVisible = _loadFailed;
    }

    private void ClearDay()
    {
        _isDayLoaded = false;
        _loadFailed = false;
        _foods.Clear();
        ShowFoods();
        UpdateSummary();
    }

    // After the day was loaded or one of its foods changed.
    private void ShowChangedDay()
    {
        ShowFoods();
        UpdateSummary();
        _dayCalories[_currentViewDate] = _foods.Sum(f => f.Calories);
        UpdateWeek();
    }

    private void UpdateWeek() => Week.Update(_currentViewDate, _dayCalories, _goal?.Calories ?? 0);

    private async Task LoadWeekAsync()
    {
        var firstDay = WeekStrip.FirstDayOfWeek(_currentViewDate);
        if (!_loadedWeeks.Add(firstDay)) return;
        try
        {
            var totals = await _httpClient.GetFromJsonAsync<List<DayTotalDto>>($"/api/daily-totals/{firstDay:yyyy-MM-dd}/{firstDay.AddDays(6):yyyy-MM-dd}");
            // A day that was already opened is newer than this answer.
            foreach (var total in totals ?? new()) _dayCalories.TryAdd(total.Date.ToDateTime(TimeOnly.MinValue), total.Calories);
            UpdateWeek();
        }
        catch (Exception)
        {
            // The fill of the week strip is an extra: no message, the next day change tries again.
            _loadedWeeks.Remove(firstDay);
        }
    }

    private void OnExampleClicked(object? sender, EventArgs e)
    {
        FoodInput.Text = (sender as Button)?.Text;
        FoodInput.Focus();
    }

    private async void OnRetryClicked(object? sender, EventArgs e) => await LoadFoodsForDate(_currentViewDate);

    private async void OnAddFoodClicked(object? sender, EventArgs e)
    {
        string userInput = FoodInput.Text;
        if (string.IsNullOrWhiteSpace(userInput) || !AddButton.IsEnabled) return;

        AddButton.IsEnabled = false;
        _ = FoodInput.HideSoftInputAsync(CancellationToken.None);
        try
        {
            if (MoveToNewDayIfNeeded()) await ChangeDateAsync(_currentViewDate);

            DateTime targetDate = _currentViewDate;
            List<FoodItemDto>? returnedFoods = null;
            _ = ShowPendingAsync(userInput, targetDate);

            bool sent = await TrySendAsync(async () =>
            {
                string dateQuery = targetDate.ToString("yyyy-MM-dd");
                var response = await _httpClient.PostAsJsonAsync($"/api/analyze-food?date={dateQuery}", userInput);
                response.EnsureSuccessStatusCode();
                returnedFoods = await response.Content.ReadFromJsonAsync<List<FoodItemDto>>();
            }, HidePending);
            if (!sent) return;

            if (returnedFoods == null || returnedFoods.Count == 0)
            {
                await Sheet.ShowMessageAsync(AppResources.FoodNotRecognized, AppResources.FoodNotRecognizedMessage);
                return;
            }

            if (FoodInput.Text == userInput) FoodInput.Text = string.Empty;

            // The user may have moved to another day while waiting; the food is saved and will show on its own day.
            if (targetDate != _currentViewDate)
            {
                _dayCalories.Remove(targetDate);
                _loadedWeeks.Remove(WeekStrip.FirstDayOfWeek(targetDate));
                await LoadWeekAsync();
                return;
            }

            // Without the day's earlier foods, the new one would look like the only entry.
            if (_isLoading || !_isDayLoaded)
            {
                await LoadFoodsForDate(_currentViewDate);
                return;
            }

            foreach (var food in returnedFoods)
            {
                if (_foods.Any(f => f.Id == food.Id)) continue;
                _foods.Add(food);
                _newFoodIds.Add(food.Id);
            }
            _wave.Splash();
            ShowChangedDay();
            _ = ShowAddedAsync(returnedFoods);
        }
        finally
        {
            AddButton.IsEnabled = true;
        }
    }

    // Shows the food in the list while its calories are being calculated.
    private async Task ShowPendingAsync(string text, DateTime date)
    {
        int noticeId = ++_noticeId;
        _pendingDate = date;
        PendingBar.IsVisible = true;
        PendingFoodLabel.Text = text;
        PendingStatusLabel.Text = AppResources.Calculating;
        ShowFoods();
        _ = FoodScroll.ScrollToAsync(0, 0, true);

        if (IsMotionEnabled)
        {
            double distance = Math.Max(Width, 320);
            new Animation(x => PendingBar.TranslationX = x, -90, distance, Easing.SinInOut)
                .Commit(PendingBar, "Pending", 16, 1300, repeat: () => _pendingDate == date);
        }

        await Task.Delay(8000);
        if (_pendingDate == date && noticeId == _noticeId) PendingStatusLabel.Text = AppResources.ServerWaking;
    }

    private void HidePending()
    {
        _pendingDate = null;
        PendingBar.AbortAnimation("Pending");
        ShowFoods();
    }

    // Confirms the result at the top, because the new food may be further down in its meal.
    private async Task ShowAddedAsync(List<FoodItemDto> foods)
    {
        int noticeId = ++_noticeId;
        PendingBar.IsVisible = false;
        PendingFoodLabel.Text = string.Join(", ", foods.Select(f => f.FoodName));
        PendingStatusLabel.Text = string.Format(AppResources.Added, foods.Sum(f => f.Calories).ToString("N0"));
        PendingRow.IsVisible = true;

        await Task.Delay(3000);
        if (noticeId == _noticeId) PendingRow.IsVisible = false;
    }

    // A newly added food slides in and is highlighted for a moment, so it is easy to find among the meals.
    private async void OnFoodRowLoaded(object? sender, EventArgs e)
    {
        if (sender is not Grid { BindingContext: FoodRow { IsNew: true } } row) return;

        row.BackgroundColor = Color.FromArgb("#E3D4FF");
        row.TranslationX = -40;
        row.Opacity = 0;
        _ = row.FadeToAsync(1, 260);
        await row.TranslateToAsync(0, 0, 320, Easing.CubicOut);
        new Animation(a => row.BackgroundColor = Color.FromArgb("#E3D4FF").WithAlpha((float)a), 1, 0).Commit(row, "Highlight", 16, 1200, Easing.CubicIn);
    }

    // Looks the item up by Id, because the list may have been reloaded while the request was running.
    private void ReplaceFood(FoodItemDto updatedFood)
    {
        var existing = _foods.FirstOrDefault(f => f.Id == updatedFood.Id);
        if (existing == null) return;

        _foods[_foods.IndexOf(existing)] = updatedFood;
        ShowChangedDay();
    }

    private Task<bool> UpdateFoodAsync(FoodItemDto updatedFood) => TrySendAsync(async () =>
    {
        var response = await _httpClient.PutAsJsonAsync($"/api/update-food/{updatedFood.Id}", updatedFood);
        response.EnsureSuccessStatusCode();
    });

    private void UpdateSummary()
    {
        double calories = _foods.Sum(f => f.Calories);
        double ratio = _goal == null ? 0 : calories / _goal.Calories;

        _wave.SetRatio(ratio, IsMotionEnabled);
        _ring.SetRatio(ratio, IsMotionEnabled);
        if (!IsMotionEnabled) DrawSummary();

        AnimateCalories(calories);
        GoalLabel.Text = _goal == null ? "kcal" : $"/ {_goal.Calories:N0} kcal";

        double remaining = _goal == null ? 0 : Math.Round(_goal.Calories - calories);
        RemainingLabel.Text = _goal == null ? AppResources.SetGoal
            : remaining > 0 ? string.Format(AppResources.KcalLeft, remaining.ToString("N0"))
            : remaining < 0 ? string.Format(AppResources.KcalOver, (-remaining).ToString("N0"))
            : AppResources.GoalReached;

        ProteinBar.Update(_foods.Sum(f => f.ProteinGrams), _goal?.Protein ?? 0);
        CarbsBar.Update(_foods.Sum(f => f.CarbsGrams), _goal?.Carbs ?? 0);
        FatBar.Update(_foods.Sum(f => f.FatGrams), _goal?.Fat ?? 0);
    }

    // The number counts up or down to the new total.
    private void AnimateCalories(double target)
    {
        this.AbortAnimation("Calories");
        new Animation(v =>
        {
            _shownCalories = v;
            TotalLabel.Text = v.ToString("N0");
        }, _shownCalories, target).Commit(this, "Calories", 16, 700, Easing.CubicOut);
    }

    private async void OnFoodClicked(object? sender, EventArgs e)
    {
        if (Sheet.IsOpen || sender is not Button { BindingContext: FoodRow { Food: var selectedFood } }) return;

        string? action = await Sheet.PickAsync(selectedFood.FoodName, $"{selectedFood.Portion}, {selectedFood.Calories:N0} kcal",
            new(AppResources.AdjustWeight), new(AppResources.ChangeMeal), new(AppResources.Delete, IsDestructive: true));

        if (action == AppResources.Delete)
        {
            bool deleted = await TrySendAsync(async () =>
            {
                var response = await _httpClient.DeleteAsync($"/api/delete-food/{selectedFood.Id}");
                // Not found means it is already gone, for example after a retry.
                if (response.StatusCode != HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
            });

            if (deleted && _foods.FirstOrDefault(f => f.Id == selectedFood.Id) is { } existing)
            {
                _foods.Remove(existing);
                ShowChangedDay();
            }
        }
        else if (action == AppResources.AdjustWeight)
        {
            string? result = await Sheet.ShowPanelAsync<string>(AppResources.AdjustWeight, $"{selectedFood.FoodName}, {selectedFood.Portion}", new AmountPanel(Sheet, selectedFood));

            if (string.IsNullOrWhiteSpace(result))
            {
                // Cancelled
            }
            else if (!PortionHelper.TryScale(selectedFood.Portion, result, out string newPortion, out double multiplier))
            {
                await Sheet.ShowMessageAsync(AppResources.AdjustWeight, AppResources.InvalidAmount);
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
            var meals = new (string Name, MealType Type)[]
            {
                (AppResources.Morning, MealType.Sabah), (AppResources.Noon, MealType.Ogle), (AppResources.Evening, MealType.Aksam),
                (AppResources.Snack, MealType.AraOgun), (AppResources.UnknownMeal, MealType.BilinmeyenOgun)
            };
            string? mealAction = await Sheet.PickAsync(AppResources.SelectMeal, selectedFood.FoodName,
                meals.Select(m => new SheetOption(m.Name, IsSelected: m.Type == selectedFood.MealType)).ToArray());

            if (mealAction != null)
            {
                MealType parsedType = meals.First(m => m.Name == mealAction).Type;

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
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _subscribedWindow = Window;
        if (_subscribedWindow != null)
        {
            _subscribedWindow.Resumed += OnWindowResumed;
            _subscribedWindow.Stopped += OnWindowStopped;
        }

        StartWave();
        MoveToNewDayIfNeeded();
        await LoadFoodsForDate(_currentViewDate);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (_subscribedWindow != null)
        {
            _subscribedWindow.Resumed -= OnWindowResumed;
            _subscribedWindow.Stopped -= OnWindowStopped;
        }
        _subscribedWindow = null;

        _loadCts?.Cancel();
        _waveTimer?.Stop();
    }

    // Android back button: closes the open sheet instead of the app.
    protected override bool OnBackButtonPressed()
    {
        if (!Sheet.IsOpen) return base.OnBackButtonPressed();
        Sheet.Close();
        return true;
    }

    private void OnWindowStopped(object? sender, EventArgs e) => _waveTimer?.Stop();

    private async void OnWindowResumed(object? sender, EventArgs e)
    {
        StartWave();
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
        ClearDay();

        Exception? error = null;
        _isLoading = true;
        ChangePendingRequests(+1);
        try
        {
            await EnsureAuthorizedClient();
            string dateString = targetDate.ToString("yyyy-MM-dd");
            var savedFoods = await _httpClient.GetFromJsonAsync<List<FoodItemDto>>($"/api/get-foods/{dateString}", loadCts.Token);
            if (loadCts.IsCancellationRequested) return;

            _foods.Clear();
            _foods.AddRange(savedFoods ?? new());
            _isDayLoaded = true;
            ShowChangedDay();
            _ = LoadWeekAsync();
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

        if (error == null) return;
        _loadFailed = true;
        ShowFoods();
        await ShowErrorAsync(error);
    }

    private void UpdateDateUI()
    {
        NextDayButton.IsEnabled = _currentViewDate < DateTime.Today;

        string day = _currentViewDate.ToString("M");
        if (_currentViewDate == DateTime.Today) DateLabel.Text = $"{AppResources.Today}, {day}";
        else if (_currentViewDate == DateTime.Today.AddDays(-1)) DateLabel.Text = $"{AppResources.Yesterday}, {day}";
        else if (_currentViewDate.Year == DateTime.Today.Year) DateLabel.Text = $"{_currentViewDate:dddd}, {day}";
        else DateLabel.Text = _currentViewDate.ToString("D");

        UpdateWeek();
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
        ClearDay();

        var currentClick = ++_dateChangeClickCount;
        if (waitForMoreClicks) await Task.Delay(300);
        if (currentClick == _dateChangeClickCount) await LoadFoodsForDate(_currentViewDate);
    }

    // Follows the "remove animations" accessibility setting of the device.
    private static bool IsMotionEnabled
    {
        get
        {
#if ANDROID
            return !OperatingSystem.IsAndroidVersionAtLeast(26) || Android.Animation.ValueAnimator.AreAnimatorsEnabled();
#elif WINDOWS
            return new Windows.UI.ViewManagement.UISettings().AnimationsEnabled;
#elif IOS || MACCATALYST
            return !UIKit.UIAccessibility.IsReduceMotionEnabled;
#else
            return true;
#endif
        }
    }

    private void StartWave()
    {
        if (!IsMotionEnabled)
        {
            _waveTimer?.Stop();
            DrawSummary();
            return;
        }
        if (_waveTimer == null)
        {
            _waveTimer = Dispatcher.CreateTimer();
            _waveTimer.Interval = TimeSpan.FromMilliseconds(33);   // ~30 fps
            _waveTimer.Tick += (s, e) =>
            {
                long now = Stopwatch.GetTimestamp();
                float dt = Math.Min((float)((now - _lastWaveTick) / (double)Stopwatch.Frequency), 0.1f);
                _lastWaveTick = now;

                // No need to draw while the card is scrolled out of view.
                if (FoodScroll.ScrollY > 200) return;
                _wave.Tick(dt);
                _ring.Tick(dt);
                DrawSummary();
            };
        }

        if (_waveTimer.IsRunning) return;
        _lastWaveTick = Stopwatch.GetTimestamp();
        _waveTimer.Start();
    }

    // On narrow phones a smaller ring leaves enough room for the macros.
    private void OnCardSizeChanged(object? sender, EventArgs e)
    {
        if (sender is not Border { Width: > 0 } card) return;
        bool isNarrow = card.Width < 350;
        RingArea.WidthRequest = RingArea.HeightRequest = isNarrow ? 118 : 148;
        TotalLabel.FontSize = isNarrow ? 32 : 42;
        GoalLabel.FontSize = isNarrow ? 12 : 13;
    }

    private void DrawSummary()
    {
        WaveView.Invalidate();
        RingView.Invalidate();
    }

    private async void OnWeekDaySelected(object? sender, DateTime date)
    {
        MoveToNewDayIfNeeded();
        if (date != _currentViewDate) await ChangeDateAsync(date);
    }

    private async void OnDateSelected(object? sender, DateChangedEventArgs e)
    {
        if (!e.NewDate.HasValue || _currentViewDate.Date == e.NewDate.Value.Date) return;
        await ChangeDateAsync(e.NewDate.Value);
    }
}