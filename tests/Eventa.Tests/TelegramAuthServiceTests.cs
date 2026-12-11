using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Eventa.Api.Auth;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Eventa.Tests;

public sealed class TelegramAuthServiceTests
{
    private const string BotToken = "123456:TEST_TOKEN";

    [Fact]
    public void TryVerify_AcceptsValidSignature()
    {
        var service = CreateService();
        var id = 42L;
        var authDate = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var hash = BuildHash(id, authDate, "Даня", "dimon_backend");

        var ok = service.TryVerify(
            id, "Даня", null, "dimon_backend", null, authDate, hash,
            out var user, out var error);

        Assert.True(ok, error);
        Assert.NotNull(user);
        Assert.Equal(id, user!.Id);
        Assert.Equal("dimon_backend", user.Username);
    }

    [Fact]
    public void TryVerify_RejectsTamperedSignatureAndStaleDate()
    {
        var service = CreateService();
        var id = 42L;
        var authDate = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var hash = BuildHash(id, authDate, "Даня", "dimon_backend");

        Assert.False(service.TryVerify(
            id, "Другой", null, "dimon_backend", null, authDate, hash,
            out _, out _));

        Assert.False(service.TryVerify(
            id, "Даня", null, "dimon_backend", null, authDate - 600, hash,
            out _, out _));
    }

    private static TelegramAuthService CreateService()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TELEGRAM_BOT_TOKEN"] = BotToken,
                ["TELEGRAM_BOT_USERNAME"] = "eventa_bot"
            })
            .Build();

        return new TelegramAuthService(configuration);
    }

    private static string BuildHash(long id, long authDate, string firstName, string username)
    {
        var fields = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["auth_date"] = authDate.ToString(CultureInfo.InvariantCulture),
            ["first_name"] = firstName,
            ["id"] = id.ToString(CultureInfo.InvariantCulture),
            ["username"] = username
        };

        var dataCheckString = string.Join("\n", fields.Select(x => $"{x.Key}={x.Value}"));
        var secret = SHA256.HashData(Encoding.UTF8.GetBytes(BotToken));
        var hash = HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes(dataCheckString));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
