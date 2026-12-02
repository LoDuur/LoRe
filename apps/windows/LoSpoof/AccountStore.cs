using System.Security.Cryptography;
using System.Text.Json;

namespace LoSpoof;

internal sealed record StoredAccount(long UserId, string Cookie, string ApiKey);

internal static class AccountStore
{
    private static readonly byte[] Entropy = "LoSpoof.accounts.v1"u8.ToArray();

    public static (IReadOnlyList<StoredAccount> Accounts, IReadOnlyList<string> Errors) LoadAll()
    {
        var accounts = new List<StoredAccount>();
        var errors = new List<string>();
        if (!Directory.Exists(AppPaths.AccountsDirectory))
        {
            return (accounts, errors);
        }

        foreach (var path in Directory.EnumerateFiles(AppPaths.AccountsDirectory, "*.bin"))
        {
            var protectedBytes = File.ReadAllBytes(path);
            try
            {
                var plainBytes = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
                if (JsonSerializer.Deserialize<StoredAccount>(plainBytes) is { } account)
                {
                    accounts.Add(account);
                }
            }
            catch (Exception error) when (error is CryptographicException or JsonException)
            {
                errors.Add($"Couldn't read the saved account {Path.GetFileNameWithoutExtension(path)}: {error.Message}");
            }
        }
        return (accounts, errors);
    }

    public static void Save(StoredAccount account)
    {
        var plainBytes = JsonSerializer.SerializeToUtf8Bytes(account);
        var protectedBytes = ProtectedData.Protect(plainBytes, Entropy, DataProtectionScope.CurrentUser);
        AppPaths.WriteFileAtomically(PathFor(account.UserId), protectedBytes);
    }

    public static void Delete(long userId)
    {
        var path = PathFor(userId);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static string PathFor(long userId) => Path.Combine(AppPaths.AccountsDirectory, $"{userId}.bin");
}
