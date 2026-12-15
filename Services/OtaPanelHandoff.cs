using System.Security.Cryptography;
using System.Text;

namespace Application.Services;

/// <summary>
/// Reads the OTA handoff token. Missing, expired, or invalid tokens return false
/// and leave the current request unchanged.
/// Payload: base64(username)|base64(tripCode)|unixExpiry, then HMAC-SHA256.
/// </summary>
public static class OtaPanelHandoff
{
    public static bool TryReadUserName(string? secret, string? token, string? tripCode, out string userName)
    {
        userName = string.Empty;
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(tripCode))
        {
            return false;
        }

        var parts = token.Split('.');
        if (parts.Length != 2)
        {
            return false;
        }

        byte[] payloadBytes;
        byte[] signature;
        try
        {
            payloadBytes = FromBase64Url(parts[0]);
            signature = FromBase64Url(parts[1]);
        }
        catch (FormatException)
        {
            return false;
        }

        var payload = Encoding.UTF8.GetString(payloadBytes);
        var expected = Sign(secret, payload);
        if (signature.Length != expected.Length || !CryptographicOperations.FixedTimeEquals(signature, expected))
        {
            return false;
        }

        var fields = payload.Split('|');
        if (fields.Length != 3
            || !long.TryParse(fields[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var expiryUnix))
        {
            return false;
        }

        if (DateTimeOffset.FromUnixTimeSeconds(expiryUnix) < DateTimeOffset.UtcNow)
        {
            return false;
        }

        string tokenTripCode;
        try
        {
            userName = Encoding.UTF8.GetString(Convert.FromBase64String(fields[0])).Trim();
            tokenTripCode = Encoding.UTF8.GetString(Convert.FromBase64String(fields[1]));
        }
        catch (FormatException)
        {
            userName = string.Empty;
            return false;
        }

        return string.Equals(tokenTripCode, tripCode, StringComparison.Ordinal)
            && !string.IsNullOrWhiteSpace(userName);
    }

    private static byte[] Sign(string secret, string payload)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
    }

    private static byte[] FromBase64Url(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=');
        return Convert.FromBase64String(padded);
    }
}
