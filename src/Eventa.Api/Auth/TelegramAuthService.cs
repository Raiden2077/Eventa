using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Eventa.Api.Auth;

public sealed record TelegramUser(
    long Id,
    string FirstName,
    string? LastName,
    string? Username,
    string? PhotoUrl);

public sealed class TelegramAuthService(IConfiguration configuration)
{
    private readonly string _botToken = configuration["TELEGRAM_BOT_TOKEN"] ?? string.Empty;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_botToken);

    public string BotUsername => configuration["TELEGRAM_BOT_USERNAME"] ?? string.Empty;

    public bool TryVerify(
        long id,
        string? firstName,
        string? lastName,
        string? username,
        string? photoUrl,
        long authDate,
        string? hash,
        out TelegramUser? user,
        out string? error)
    {
        user = null;
        error = null;

        if (!IsConfigured)
        {
            error = "Telegram-вход не настроен.";
            return false;
        }

        if (id <= 0 || string.IsNullOrWhiteSpace(hash) || hash.Length != 64)
        {
            error = "Некорректные данные Telegram.";
            return false;
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (authDate <= 0 || Math.Abs(now - authDate) > 300)
        {
            error = "Ссылка Telegram устарела. Попробуй войти ещё раз.";
            return false;
        }

        var fields = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["auth_date"] = authDate.ToString(CultureInfo.InvariantCulture),
            ["id"] = id.ToString(CultureInfo.InvariantCulture)
        };

        if (!string.IsNullOrWhiteSpace(firstName)) fields["first_name"] = firstName;
        if (!string.IsNullOrWhiteSpace(lastName)) fields["last_name"] = lastName;
        if (!string.IsNullOrWhiteSpace(username)) fields["username"] = username;
        if (!string.IsNullOrWhiteSpace(photoUrl)) fields["photo_url"] = photoUrl;

        var dataCheckString = string.Join("\n", fields.Select(x => $"{x.Key}={x.Value}"));
        var secretKey = SHA256.HashData(Encoding.UTF8.GetBytes(_botToken));
        var expected = HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes(dataCheckString));
        var expectedHex = Convert.ToHexString(expected).ToLowerInvariant();

        var actualBytes = Encoding.ASCII.GetBytes(hash.Trim().ToLowerInvariant());
        var expectedBytes = Encoding.ASCII.GetBytes(expectedHex);
        if (actualBytes.Length != expectedBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes))
        {
            error = "Подпись Telegram не совпала.";
            return false;
        }

        user = new TelegramUser(
            id,
            string.IsNullOrWhiteSpace(firstName) ? "Студент" : firstName.Trim(),
            string.IsNullOrWhiteSpace(lastName) ? null : lastName.Trim(),
            string.IsNullOrWhiteSpace(username) ? null : username.Trim().TrimStart('@'),
            string.IsNullOrWhiteSpace(photoUrl) ? null : photoUrl.Trim());
        return true;
    }
}
