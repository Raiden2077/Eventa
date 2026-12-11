namespace Eventa.Api.Data;

public static class EventCategories
{
    public const string All = "ВСЕ";
    public const string Hackathons = "ХАКАТОНЫ";
    public const string Parties = "ТУСЫ И КЛУБЫ";
    public const string Sport = "СПОРТ";
    public const string Lectures = "ЛЕКЦИИ И НАУКА";

    public static readonly string[] Values = [Hackathons, Parties, Sport, Lectures];

    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        Values.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase);

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return Values.FirstOrDefault(x => string.Equals(x, value.Trim(), StringComparison.OrdinalIgnoreCase))
               ?? value.Trim().ToUpperInvariant();
    }
}
