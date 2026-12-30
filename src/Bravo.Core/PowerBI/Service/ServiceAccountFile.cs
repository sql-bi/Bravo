using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Reads and writes the encrypted file that holds the user's Power BI account.
/// </summary>
internal sealed class ServiceAccountFile(DataFolder dataFolder, IServiceAccountProtector protector)
{
    // Not .msalcache, which belongs to Bravo 1.x and must stay as it is.
    private const string FileName = "powerbi-account.bin";

    private readonly DataFolder _dataFolder = dataFolder;
    private readonly IServiceAccountProtector _protector = protector;

    /// <summary>
    /// Returns the account, or <see langword="null"/> if there isn't one or the file can't be read, for example because
    /// it's damaged or comes from another computer.
    /// </summary>
    public ServiceAccount? Read()
    {
        try
        {
            var data = _dataFolder.ReadFile(FileName);

            return data is null ? null : JsonSerializer.Deserialize<ServiceAccount>(_protector.Unprotect(data));
        }
        catch (Exception exception) when (IsFileError(exception) || exception is JsonException)
        {
            return null;
        }
    }

    public Result Save(ServiceAccount account)
    {
        try
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(account);
            _dataFolder.WriteFile(FileName, _protector.Protect(json));

            return Result.Success;
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return ServiceErrors.AccountNotSaved(exception);
        }
    }

    public Result Delete()
    {
        try
        {
            _dataFolder.DeleteFile(FileName);

            return Result.Success;
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return ServiceErrors.AccountNotDeleted(exception);
        }
    }

    private static bool IsFileError(Exception exception)
    {
        return exception is CryptographicException or IOException or UnauthorizedAccessException;
    }
}
