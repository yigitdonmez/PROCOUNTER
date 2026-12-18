using System.Globalization;
using System.Text.RegularExpressions;

namespace CalorieTracker.Mobile;

public static class PortionHelper
{
    // "1 1/2", "1/2", "1.000", "1,5", "100"
    private const string Number = @"(?:[0-9]+\s+[0-9]+/[0-9]+|[0-9]+/[0-9]+|[0-9]+(?:[.,][0-9]+)*)";

    // The first number that is not a percentage, so "%3 yağlı süt, 200 ml" gives 200.
    private static readonly Regex AmountRegex = new($@"(?<![%0-9.,/]){Number}(?![0-9]|\s*%)");
    private static readonly Regex WeightRegex = new($@"(?<![%0-9.,/]){Number}(?=\s*(?:kg|gram|grams|gr|g|ml|cl|lt|l|oz)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex PerPieceRegex = new(@"\b(?:her|each|per|tanesi)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex LargeUnitRegex = new(@"^\s*(?:kg|kilo|lt|l|litre|liter)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static (double Amount, string Unit) Parse(string portion)
    {
        var match = AmountRegex.Match(portion);
        if (!match.Success) return (1, portion);

        var unit = portion[(match.Index + match.Length)..];
        return (ToNumber(match.Value, unit), unit.Trim());
    }

    public static bool TryScale(string portion, string input, out string newPortion, out double multiplier)
    {
        newPortion = portion;
        multiplier = 1;

        var (currentAmount, unit) = Parse(portion);
        var newAmount = Math.Round(ToNumber(input.Trim(), unit), 2);
        if (currentAmount <= 0 || newAmount <= 0) return false;

        var scale = newAmount / currentAmount;
        multiplier = scale;

        var match = AmountRegex.Match(portion);
        if (!match.Success)
        {
            newPortion = $"{Format(newAmount)} × {portion}";
            return true;
        }

        // "1 dilim (100 g)" -> "2 dilim (200 g)", but "2 adet (her biri 60 g)" keeps its per-piece weight.
        var rest = portion[(match.Index + match.Length)..];
        if (!PerPieceRegex.IsMatch(rest))
            rest = WeightRegex.Replace(rest, m => Format(ToNumber(m.Value, rest[(m.Index + m.Length)..]) * scale));

        newPortion = portion[..match.Index] + Format(newAmount) + rest;
        return true;
    }

    // At most two decimals, so the result can never be read back as a thousands separator.
    public static string Format(double value) => value.ToString("0.##");

    // Returns 0 when the text is not a valid amount.
    private static double ToNumber(string text, string unit)
    {
        var fraction = Regex.Match(text, @"^(?:([0-9]+)\s+)?([0-9]+)/([0-9]+)$");
        if (fraction.Success)
        {
            var whole = fraction.Groups[1].Success ? ParseInvariant(fraction.Groups[1].Value) : 0;
            var denominator = ParseInvariant(fraction.Groups[3].Value);
            return denominator == 0 ? 0 : whole + ParseInvariant(fraction.Groups[2].Value) / denominator;
        }

        // "1.000 g" is a thousand grams, while "0.125 g" and "1.250 kg" are decimals.
        if (Regex.IsMatch(text, @"^[1-9][0-9]{0,2}(?:[.,][0-9]{3})+$") && !LargeUnitRegex.IsMatch(unit))
            text = text.Replace(".", "").Replace(",", "");

        return ParseInvariant(text.Replace(",", "."));
    }

    private static double ParseInvariant(string text) =>
        double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : 0;
}
