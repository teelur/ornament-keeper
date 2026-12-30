using System.Buffers.Binary;
using System.Net.Http.Json;
using System.Security.Cryptography;

namespace OrnamentKeeper.Tests;

/// <summary>Stands in for an authenticator app, as described in RFC 6238.</summary>
public static class Authenticator
{
    private record Setup(string Secret, string Uri);

    private record RecoveryCodes(string[] Codes);

    public static string Code(string secret)
    {
        var step = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(step, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        var hash = HMACSHA1.HashData(FromBase32(secret), step);
        var number = BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(hash[^1] & 0xf, 4)) & int.MaxValue;
        return (number % 1_000_000).ToString("D6");
    }

    public static async Task<(string Secret, string[] RecoveryCodes)> TurnOnAsync(
        HttpClient client,
        string password
    )
    {
        var response = await client.PostAsJsonAsync("/api/auth/two-factor/setup", new { password });
        response.EnsureSuccessStatusCode();
        var secret = (await response.Content.ReadFromJsonAsync<Setup>())!.Secret;

        response = await client.PostAsJsonAsync("/api/auth/two-factor/enable", new { code = Code(secret) });
        response.EnsureSuccessStatusCode();
        return (secret, (await response.Content.ReadFromJsonAsync<RecoveryCodes>())!.Codes);
    }

    private static byte[] FromBase32(string text)
    {
        var bytes = new List<byte>();
        int buffer = 0,
            bits = 0;
        foreach (var letter in text)
        {
            buffer = (buffer << 5) | "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(letter);
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                bytes.Add((byte)(buffer >> bits));
            }
        }
        return [.. bytes];
    }
}
