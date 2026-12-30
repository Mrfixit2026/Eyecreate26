using System.Security.Cryptography;
using System.Text;

namespace OTW.Api;

public static class AuthClaims
{
    public const string OrganizationId = "organization_id";
}

public static class RateLimitPolicies
{
    public const string Authentication = "authentication";
}

public static class SqliteErrorCodes
{
    public const int Constraint = 19;
}

public static class PasswordHash
{
    private const int Iterations = 600_000;
    private const int SaltLength = 16;
    private const int HashLength = 32;

    public static string Create(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltLength);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            Iterations,
            HashAlgorithmName.SHA256,
            HashLength);
        return $"pbkdf2-sha256${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string encodedHash)
    {
        var parts = encodedHash.Split('$');
        if (parts.Length != 4
            || parts[0] != "pbkdf2-sha256"
            || !int.TryParse(parts[1], out var iterations)
            || iterations is < 100_000 or > 1_000_000)
        {
            return false;
        }

        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            if (salt.Length != SaltLength || expected.Length != HashLength)
            {
                return false;
            }

            var actual = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(password),
                salt,
                iterations,
                HashAlgorithmName.SHA256,
                HashLength);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

public static class RequestValidation
{
    public static bool IsValidOrganizationName(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= 160;

    public static bool IsValidPerson(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= 120;

    public static bool IsValidSchoolName(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= 120;

    public static bool IsValidPassword(string? value) =>
        value is { Length: >= 12 and <= 128 };

    public static bool IsValidEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 254)
        {
            return false;
        }

        return System.Net.Mail.MailAddress.TryCreate(value, out var address)
            && string.Equals(address.Address, value, StringComparison.OrdinalIgnoreCase)
            && !value.Contains('\r')
            && !value.Contains('\n');
    }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}

public sealed record BootstrapRequest(string AdministratorName, string Email, string Password);
public sealed record LoginRequest(string Email, string Password);
public sealed record CreateOrganizationRequest(
    string Name,
    string AdministratorName,
    string AdministratorEmail,
    string AdministratorPassword);
public sealed record CreateSchoolRequest(string Name);
