using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Bravo.Core.PowerBI.Service;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class ServiceAccountFileTests : IDisposable
{
    // An account that an installed version of Bravo has saved must stay readable.
    private const string FileName = "powerbi-account.bin";

    private static readonly ServiceCloud s_cloud = FakeServiceHandler.CreateCloud("GlobalCloud");

    private static readonly ServiceAccount s_account = new()
    {
        Email = "user@contoso.com",
        Name = "Contoso User",
        Cloud = s_cloud,
        Clouds = [s_cloud],
        Photo = new ServicePhoto("image/gif", [1, 2, 3]),
        UseSystemBrowser = true,
        TokenCache = Encoding.UTF8.GetBytes("refresh-token"),
    };

    private readonly ServiceAccountFile _file;
    private readonly TemporaryFolder _folder = new();

    public ServiceAccountFileTests()
    {
        _file = CreateFile(_folder.Path);
    }

    private string FilePath => Path.Combine(_folder.Path, FileName);

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void Read_ReturnsSavedAccount()
    {
        Assert.True(_file.Save(s_account).IsSuccess);

        var account = _file.Read();

        Assert.Equivalent(s_account, account, strict: true);
        Assert.Equal([FileName], _folder.GetFileNames());
    }

    [Fact]
    public void Save_CreatesFolder()
    {
        var file = CreateFile(Path.Combine(_folder.Path, "Missing"));

        Assert.True(file.Save(s_account).IsSuccess);

        Assert.NotNull(file.Read());
    }

    [Fact]
    public void Save_WritesOnlyProtectedData()
    {
        _file.Save(s_account);

        var data = File.ReadAllBytes(FilePath);
        Assert.Equal(ReversingProtector.Prefix, data[0]);
        Assert.DoesNotContain("contoso", Encoding.UTF8.GetString(data), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Read_ReturnsNullWithoutFile()
    {
        Assert.Null(_file.Read());
        Assert.Empty(_folder.GetFileNames());
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("Not encrypted by this user")]
    public void Read_ReturnsNullForDamagedFile(string content)
    {
        File.WriteAllText(FilePath, content);

        Assert.Null(_file.Read());

        Assert.True(_file.Save(s_account).IsSuccess);
        Assert.NotNull(_file.Read());
    }

    [Fact]
    public void Delete_DeletesOnlyItsFile()
    {
        // Bravo 1.x keeps its tokens here.
        File.WriteAllText(Path.Combine(_folder.Path, ".msalcache"), "1.x");
        _file.Save(s_account);

        // Bravo leaves this one behind if it's stopped while it saves the account.
        File.WriteAllText(Path.Combine(_folder.Path, "powerbi-account.tmp.bin"), "");

        Assert.True(_file.Delete().IsSuccess);
        Assert.True(_file.Delete().IsSuccess);

        Assert.Equal([".msalcache"], _folder.GetFileNames());
        Assert.Equal("1.x", _folder.ReadFile(".msalcache"));
    }

    [Fact]
    public void Delete_ReportsFileThatCannotBeDeleted()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Linux deletes files that are open.");
        _file.Save(s_account);
        using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);

        var result = _file.Delete();

        Assert.Equal("power-bi/service/account-not-deleted", result.Error?.Code);
    }

    [Fact]
    public void Delete_AcceptsMissingFolder()
    {
        var file = CreateFile(Path.Combine(_folder.Path, "Missing"));

        Assert.True(file.Delete().IsSuccess);
    }

    [Fact]
    public void Save_ReportsFileThatCannotBeWritten()
    {
        // A folder in the place of the file.
        Directory.CreateDirectory(FilePath);

        var result = _file.Save(s_account);

        Assert.Equal("power-bi/service/account-not-saved", result.Error?.Code);
    }

    private static ServiceAccountFile CreateFile(string folder)
    {
        return new ServiceAccountFile(new DataFolder(folder), new ReversingProtector());
    }

    /// <summary>
    /// Stands in for Windows encryption, which <c>Bravo.Platform.Windows</c> has.
    /// </summary>
    private sealed class ReversingProtector : IServiceAccountProtector
    {
        public const byte Prefix = 0xFF;

        public byte[] Protect(byte[] data)
        {
            return [Prefix, .. data.Reverse()];
        }

        public byte[] Unprotect(byte[] data)
        {
            return data is [Prefix, .. var reversed]
                ? [.. reversed.Reverse()]
                : throw new CryptographicException("The data isn't protected.");
        }
    }
}
