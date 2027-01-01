using System.Security.Cryptography;
using Agoda.IoC.Core;
using Codex.Application.Features.Ai.Integrations;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Codex.Application.Features.Backups;

// Protects the passphrase and the S3 secret key with the key ring in CODEX_DATA_PROTECTION_DIR, under the backups' own
// application name and purpose. Never with the cookie ring: that one is in the database, so a plain dump would open the
// passphrase and with it every AI key.
[RegisterSingleton]
public sealed class BackupSecrets
{
    private const string ApplicationName = "codex-backups";
    private const string Purpose = "Codex.Backups.Secret.v1";

    // Only the path until a secret is protected or read: the host builds this as it starts, in every role, and a folder
    // that can't be used must not stop it.
    private readonly string? _keyFolder;
    private IDataProtector? _protector;

    public BackupSecrets(IConfiguration configuration, IHostEnvironment environment)
        => _keyFolder = KeyFolderPath(configuration, environment);

    // The setting is set; whether the folder can be used shows on the first Protect or Unprotect.
    public bool HasKeyFolder => _keyFolder is not null;

    // The key folder's full path, which may not exist yet; null when the setting is unset. Resolved as
    // AiIntegrationServices resolves it, so both use one ring.
    public static string? KeyFolderPath(IConfiguration configuration, IHostEnvironment environment)
    {
        var folder = configuration[AiSettings.DataProtectionDirKey];
        return string.IsNullOrWhiteSpace(folder) ? null : Path.GetFullPath(folder, environment.ContentRootPath);
    }

    // Throws when there is no key folder, and IOException, UnauthorizedAccessException or CryptographicException when it
    // can't be created or written.
    public string Protect(string secret) =>
        Protector()?.Protect(secret)
        ?? throw new InvalidOperationException($"{AiSettings.DataProtectionDirKey} is not set.");

    // Null when there is no key folder, when it can't be created or opened, or when its ring isn't the one that protected
    // the value.
    public string? Unprotect(string protectedSecret)
    {
        try
        {
            return Protector()?.Unprotect(protectedSecret);
        }
        catch (Exception unusable) when (unusable is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private IDataProtector? Protector()
    {
        if (_protector is null && _keyFolder is not null)
        {
            _protector = DataProtectionProvider
                .Create(Directory.CreateDirectory(_keyFolder), builder => builder.SetApplicationName(ApplicationName))
                .CreateProtector(Purpose);
        }

        return _protector;
    }
}
