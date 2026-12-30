using Bravo.Core.PowerBI.Service;
using Microsoft.Identity.Client;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class ServiceAuthenticatorTests
{
    [Fact]
    public void FindAccount_SkipsPersonalAccountWithSameAddress()
    {
        const string Email = "user@contoso.com";
        // The organization of all personal accounts, as Microsoft documents it.
        var personalAccount = new FakeAccount(Email, "9188040d-6c67-4c5b-b112-36a304b66dad");
        var otherAccount = new FakeAccount("other@contoso.com", "contoso");
        var workAccount = new FakeAccount("User@Contoso.com", "contoso");

        Assert.Same(workAccount, ServiceAuthenticator.FindAccount([personalAccount, otherAccount, workAccount], Email));
        Assert.Null(ServiceAuthenticator.FindAccount([personalAccount, otherAccount], Email));
    }

    private sealed class FakeAccount(string username, string tenantId) : IAccount
    {
        public string Username { get; } = username;

        public string Environment => "login.example";

        public AccountId HomeAccountId { get; } = new($"user.{tenantId}", "user", tenantId);
    }
}
