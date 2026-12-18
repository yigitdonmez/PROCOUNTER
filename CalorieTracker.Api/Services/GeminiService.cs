using System.Text.Json;
using CalorieTracker.Shared;

namespace CalorieTracker.Api.Services;

public class GeminiService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;

    public GeminiService(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _configuration = configuration;
    }

    public async Task<List<FoodItemDto>> AnalyzeFoodAsync(string userInput, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userInput))
            throw new ArgumentException("Please enter the food you ate.");

        if (userInput.Length > 150)
            throw new ArgumentException("Input is too long. Please summarize your meal in a maximum of 150 characters.");

        var sanitizedInput = userInput.Replace("\"", "").Replace("{", "").Replace("}", "").Trim();

        var apiKey = _configuration["Gemini:ApiKey"];
        var url = $"https://generativelanguage.googleapis.com/v1beta/models/gemini-3.5-flash-lite:generateContent?key={apiKey}";

        var systemInstruction = @"You are a calorie analysis engine. Analyze the text provided by the user.
        Process only food-related items; categorize non-consumable items as Invalid Food and set their IsFound to false.
        Round all numerical values to a maximum of 2 decimal places.
        Return an array STRICTLY in JSON format. Do not write any other explanations.
        Use these integers for MealType: 0 = Breakfast, 1 = Lunch, 2 = Dinner, 3 = Snack, 4 = UnknownMeal.
        If the user specifies a meal, assign the correct number; if not, assign 4.
        Example Output:
        [
        {
            ""OriginalQuery"": ""text"",
            ""FoodName"": ""Food name"",
            ""Portion"": ""Portion"",
            ""Calories"": 250.5,
            ""ProteinGrams"": 12.5,
            ""CarbsGrams"": 30.0,
            ""FatGrams"": 8.2,
            ""MealType"": 2, 
            ""IsFound"": true
        }
        ]";

        var requestBody = new
        {
            system_instruction = new
            {
                parts = new[] { new { text = systemInstruction } }
            },
            contents = new[]
            {
                new { role = "user", parts = new[] { new { text = sanitizedInput } } }
            },
            generationConfig = new { responseMimeType = "application/json" }
        };

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.PostAsJsonAsync(url, requestBody, cancellationToken);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GeminiException("The AI service did not respond in time. Please try again.", StatusCodes.Status504GatewayTimeout, ex);
        }
        catch (HttpRequestException ex)
        {
            throw new GeminiException("The AI service could not be reached. Please try again.", StatusCodes.Status502BadGateway, ex);
        }

        using var _ = response;

        if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            throw new GeminiException("Gemini API limit reached. Please wait 1 minute and try again.", StatusCodes.Status429TooManyRequests);

        if (!response.IsSuccessStatusCode)
            throw new GeminiException($"The AI service returned an error ({(int)response.StatusCode}).", StatusCodes.Status502BadGateway);

        var result = ParseFoods(await response.Content.ReadAsStringAsync(cancellationToken), userInput);

        foreach (var item in result)
        {
            if (item.Calories < 0 || item.Calories > 5000 ||
                item.ProteinGrams < 0 || item.ProteinGrams > 500 ||
                item.CarbsGrams < 0 || item.CarbsGrams > 500 ||
                item.FatGrams < 0 || item.FatGrams > 500)
            {
                throw new GeminiException("Calculated values are outside physical limits. Please enter a clearer description.", StatusCodes.Status400BadRequest);
            }
        }

        return result;
    }

    private static List<FoodItemDto> ParseFoods(string responseJson, string userInput)
    {
        List<GeminiFoodItem?>? items;
        try
        {
            using var responseDoc = JsonDocument.Parse(responseJson);

            // A response blocked by the safety filter has no candidates or no content.
            if (!responseDoc.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0 ||
                !candidates[0].TryGetProperty("content", out var content) ||
                !content.TryGetProperty("parts", out var parts) || parts.GetArrayLength() == 0)
                return new List<FoodItemDto>();

            var jsonText = parts[0].GetProperty("text").GetString();
            if (string.IsNullOrWhiteSpace(jsonText)) return new List<FoodItemDto>();

            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            items = JsonSerializer.Deserialize<List<GeminiFoodItem?>>(jsonText, options);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new GeminiException("The AI service returned an unexpected response. Please try again.", StatusCodes.Status502BadGateway, ex);
        }

        return (items ?? new())
            .OfType<GeminiFoodItem>()
            .Where(i => i.IsFound != false
                && !string.IsNullOrWhiteSpace(i.FoodName)
                && !i.FoodName.Equals("Invalid Food", StringComparison.OrdinalIgnoreCase))
            .Select(i => new FoodItemDto
            {
                OriginalQuery = userInput,
                FoodName = Truncate(i.FoodName!, 100),
                Portion = Truncate(i.Portion ?? string.Empty, 200),
                Calories = Math.Round(i.Calories, 2),
                ProteinGrams = Math.Round(i.ProteinGrams, 2),
                CarbsGrams = Math.Round(i.CarbsGrams, 2),
                FatGrams = Math.Round(i.FatGrams, 2),
                MealType = i.MealType is { } meal && Enum.IsDefined((MealType)meal) ? (MealType)meal : MealType.BilinmeyenOgun,
                IsFound = true
            })
            .ToList();
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    // Only the fields the model is allowed to fill in; Id, UserId and the date are never taken from its output.
    private sealed class GeminiFoodItem
    {
        public string? FoodName { get; set; }
        public string? Portion { get; set; }
        public double Calories { get; set; }
        public double ProteinGrams { get; set; }
        public double CarbsGrams { get; set; }
        public double FatGrams { get; set; }
        public int? MealType { get; set; }
        public bool? IsFound { get; set; }
    }
}

public class GeminiException : Exception
{
    public int StatusCode { get; }

    public GeminiException(string message, int statusCode, Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
    }
}