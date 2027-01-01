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

    private readonly IDataProtector? _protector;

    public BackupSecrets(IConfiguration configuration, IHostEnvironment environment)
    {
        if (KeyFolderPath(configuration, environment) is { } path)
        {
            _protector = DataProtectionProvider
                .Create(new DirectoryInfo(path), builder => builder.SetApplicationName(ApplicationName))
                .CreateProtector(Purpose);
        }
    }

    public bool HasKeyFolder => _protector is not null;

    // The key folder's full path, created if it isn't there; null when the setting is unset. Resolved as
    // AiIntegrationServices resolves it, so both use one ring.
    public static string? KeyFolderPath(IConfiguration configuration, IHostEnvironment environment)
    {
        var folder = configuration[AiSettings.DataProtectionDirKey];
        if (string.IsNullOrWhiteSpace(folder))
        {
            return null;
        }

        var path = Path.GetFullPath(folder, environment.ContentRootPath);
        Directory.CreateDirectory(path);
        return path;
    }

    public string Protect(string secret) =>
        _protector?.Protect(secret)
        ?? throw new InvalidOperationException($"{AiSettings.DataProtectionDirKey} is not set.");

    // Null when there is no key folder, or when its ring isn't the one that protected the value.
    public string? Unprotect(string protectedSecret)
    {
        try
        {
            return _protector?.Unprotect(protectedSecret);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
