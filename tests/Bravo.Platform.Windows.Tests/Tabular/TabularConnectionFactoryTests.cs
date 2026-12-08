using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Activation;
using Bravo.Core.Errors;
using Bravo.Core.PowerBIService;
using Bravo.Core.Tabular;
using Bravo.Platform.Windows.PowerBIDesktop;
using Bravo.Platform.Windows.Tabular;
using Bravo.Platform.Windows.Tests.PowerBIService;
using Microsoft.AnalysisServices.Tabular;
using Microsoft.Identity.Client;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;
using AccessToken = Microsoft.AnalysisServices.AccessToken;
using ConnectionException = Microsoft.AnalysisServices.ConnectionException;

namespace Bravo.Platform.Windows.Tests.Tabular;

// No test connects to an Analysis Services instance.
public sealed class TabularConnectionFactoryTests
{
    private const string ModelId = "11111111-aaaa-bbbb-cccc-000000000001";
    private const string XmlaEndpointAddress = "powerbi://cluster.bravo.test/v1.0/myorg/Finance";

    private static readonly DateTimeOffset s_expiresOn = new(2999, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset s_refreshedExpiresOn = new(3000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly ActivatedServers _activatedServers = new();
    private readonly IPowerBICredential _credential = Substitute.For<IPowerBICredential>();
    private readonly ISemanticModelSource _semanticModelSource = Substitute.For<ISemanticModelSource>();
    private readonly PowerBIProfile _profile;

    // The databases of the server that the test connects to, by ID and name.
    private readonly List<(string Id, string Name)> _databases = [];

    // The connection string and the access token of each connection, at the time it was made.
    private readonly List<(string ConnectionString, AccessToken AccessToken)> _connections = [];

    // Whether the server of the last connection was disposed.
    private bool _isServerDisposed;

    private IReadOnlyList<PowerBIDesktopInstance> _instances = [];

    public TabularConnectionFactoryTests()
    {
        _credential.GetAccessTokenAsync(Arg.Any<CancellationToken>()).Returns(new PowerBIAccessToken("test-access-token", s_expiresOn));
        _credential.RefreshAccessTokenAsync(Arg.Any<CancellationToken>())
            .Returns(new PowerBIAccessToken("refreshed-access-token", s_refreshedExpiresOn));
        _profile = TestPowerBIService.CreateProfile(_credential);
    }

    [Theory]
    [InlineData("127.0.0.1", "127.0.0.1:51000")]
    [InlineData("::1", "localhost:51000")]
    public async Task OpenConnectionAsync_RunningInstance_ConnectsToItsEndPointWithTheWindowsIdentity(string address, string dataSource)
    {
        _instances = [Instance(new IPEndPoint(IPAddress.Parse(address), 51000))];
        _databases.Add(("8f3c1d2e", "8f3c1d2e"));

        using var connection = await OpenConnectionAsync("LocalHost:51000", "8f3c1d2e");

        Assert.Equal("8f3c1d2e", connection.Database.Name);
        var (connectionString, accessToken) = Assert.Single(_connections);
        Assert.Equal($"Data Source={dataSource};Connect Timeout=15;Application Name=Bravo;Integrated Security=SSPI", connectionString);
        Assert.Null(accessToken.Token);
    }

    // Power BI Desktop ends its Analysis Services instance when the report is closed.
    [Theory]
    [InlineData("localhost:51001")]
    [InlineData("localhost:51000;Password=x")]
    [InlineData("localhost:+51000")]
    [InlineData("localhost:051000")]
    [InlineData("localhost:0")]
    [InlineData("localhost:65536")]
    public async Task OpenConnectionAsync_LocalServerNameThatNoInstanceHas_ThrowsModelConnectionFailedWithoutConnecting(string serverName)
    {
        _instances = [Instance(new IPEndPoint(IPAddress.Loopback, 51000))];

        var exception = await Assert.ThrowsAsync<BravoException>(() => OpenConnectionAsync(serverName, "Sales"));

        Assert.Equal(ErrorCode.ModelConnectionFailed, exception.Code);
        Assert.Null(exception.InnerException);
        Assert.DoesNotContain(serverName, exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_connections);
    }

    // The web UI shows the message, and the server name comes from the request, so the message doesn't contain it.
    [Theory]
    [InlineData("server01", "Budget")]
    [InlineData("server02", "Sales")]
    [InlineData("127.0.0.1:51000", "Sales")]
    [InlineData("<b>server03</b>", "Sales")]
    public async Task OpenConnectionAsync_ServerThatNoActivationSpecified_ThrowsModelServerNotAllowedWithoutItsName(string serverName, string databaseName)
    {
        _activatedServers.Add(new AppActivationArguments { ServerName = "server01", DatabaseName = "Sales" });

        var exception = await Assert.ThrowsAsync<BravoException>(() => OpenConnectionAsync(serverName, databaseName));

        Assert.Equal(ErrorCode.ModelServerNotAllowed, exception.Code);
        Assert.DoesNotContain(serverName, exception.Message, StringComparison.Ordinal);
        Assert.Empty(_connections);
    }

    // For a report with a live connection to Analysis Services, Power BI Desktop specifies the remote server.
    [Fact]
    public async Task OpenConnectionAsync_ServerAndDatabaseThatAnActivationSpecified_ConnectsToTheServerWithoutListingTheInstances()
    {
        _activatedServers.Add(new AppActivationArguments { ServerName = "server01\\tabular", DatabaseName = "Sales" });
        _databases.Add(("Sales", "Sales"));
        var factory = CreateFactory(getInstances: () => throw new UnreachableException());

        using var connection = await factory.OpenConnectionAsync("server01\\tabular", "Sales", TestContext.Current.CancellationToken);

        var (connectionString, _) = Assert.Single(_connections);
        Assert.Equal("Data Source=server01\\tabular;Connect Timeout=15;Application Name=Bravo;Integrated Security=SSPI", connectionString);
    }

    // The activation specified the server, so it doesn't depend on the list, which Windows might also fail to read.
    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpenConnectionAsync_LocalServerNameThatAnActivationSpecifiedAndNoInstanceHas_ConnectsByThatName(bool? isProcessSnapshotFailure)
    {
        var instancesFailure = isProcessSnapshotFailure is { } isProcessSnapshot ? CreateWindowsFailure(isProcessSnapshot) : null;
        _activatedServers.Add(new AppActivationArguments { ServerName = "localhost:51001", DatabaseName = "Sales" });
        _databases.Add(("Sales", "Sales"));
        var factory = CreateFactory(getInstances: () => instancesFailure is null ? [] : throw instancesFailure);

        using var connection = await factory.OpenConnectionAsync("localhost:51001", "Sales", TestContext.Current.CancellationToken);

        var (connectionString, _) = Assert.Single(_connections);
        Assert.StartsWith("Data Source=localhost:51001;", connectionString, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpenConnectionAsync_WindowsCannotListTheInstances_ThrowsModelConnectionFailedWithTheWindowsError(bool isProcessSnapshotFailure)
    {
        var failure = CreateWindowsFailure(isProcessSnapshotFailure);
        var factory = CreateFactory(getInstances: () => throw failure);

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => factory.OpenConnectionAsync("localhost:51000", "Sales", TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ModelConnectionFailed, exception.Code);
        Assert.Same(failure, exception.InnerException);
    }

    [Fact]
    public async Task OpenConnectionAsync_InvalidOperationWithoutAWin32Error_IsNotChanged()
    {
        var failure = new InvalidOperationException("Another failure.");
        var factory = CreateFactory(getInstances: () => throw failure);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => factory.OpenConnectionAsync("localhost:51000", "Sales", TestContext.Current.CancellationToken));

        Assert.Same(failure, exception);
    }

    // The client library would sign in to such a server by itself, in a window of its own. A semantic model of the
    // Power BI service is opened by its ID instead.
    [Theory]
    [InlineData("powerbi://api.powerbi.com/v1.0/myorg/Finance")]
    [InlineData("PBIAZURE://api.powerbi.com")]
    [InlineData("pbidedicated://cluster.pbidedicated.windows.net/webapi/capacities/1")]
    [InlineData("asazure://westus.asazure.windows.net/server01")]
    [InlineData("link://friendlyname.bravo.test/")]
    [InlineData(" powerbi://api.powerbi.com/v1.0/myorg/Finance")]
    public async Task OpenConnectionAsync_ActivatedServerInTheCloud_ThrowsModelServerNotAllowed(string serverName)
    {
        _activatedServers.Add(new AppActivationArguments { ServerName = serverName, DatabaseName = "Sales" });

        var exception = await Assert.ThrowsAsync<BravoException>(() => OpenConnectionAsync(serverName, "Sales"));

        Assert.Equal(ErrorCode.ModelServerNotAllowed, exception.Code);
        Assert.Empty(_connections);
    }

    // A server name can come from a command line.
    [Fact]
    public async Task OpenConnectionAsync_ServerNameWithASeparator_StaysOneValueOfTheConnectionString()
    {
        const string ServerName = "server01;Password=secret;Initial Catalog=other";
        _activatedServers.Add(new AppActivationArguments { ServerName = ServerName, DatabaseName = "Sales" });
        _databases.Add(("Sales", "Sales"));

        using var connection = await OpenConnectionAsync(ServerName, "Sales");

        var builder = new DbConnectionStringBuilder { ConnectionString = Assert.Single(_connections).ConnectionString };
        Assert.Equal(ServerName, builder["Data Source"]);
        Assert.False(builder.ContainsKey("Password"));
        Assert.False(builder.ContainsKey("Initial Catalog"));
    }

    [Fact]
    public async Task OpenConnectionAsync_DatabaseThatTheInstanceDoesNotHave_ThrowsModelDatabaseNotFoundAndClosesTheServer()
    {
        _instances = [Instance(new IPEndPoint(IPAddress.Loopback, 51000))];
        _databases.Add(("8f3c1d2e", "8f3c1d2e"));

        var exception = await Assert.ThrowsAsync<BravoException>(() => OpenConnectionAsync("localhost:51000", "<b>Sales</b>"));

        Assert.Equal(ErrorCode.ModelDatabaseNotFound, exception.Code);
        Assert.DoesNotContain("Sales", exception.Message, StringComparison.Ordinal);
        Assert.True(_isServerDisposed);
    }

    // The library doesn't document which exceptions a connection throws.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpenConnectionAsync_ConnectionThatFails_ThrowsModelConnectionFailedAndClosesTheServer(bool isLibraryException)
    {
        _instances = [Instance(new IPEndPoint(IPAddress.Loopback, 51000))];
        Exception failure = isLibraryException
            ? new ConnectionException("The connection failed.")
            : new InvalidOperationException("The connection failed.");
        var factory = CreateFactory(connect: (server, connectionString) =>
        {
            Connect(server, connectionString);
            throw failure;
        });

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => factory.OpenConnectionAsync("localhost:51000", "Sales", TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ModelConnectionFailed, exception.Code);
        Assert.Same(failure, exception.InnerException);
        Assert.True(_isServerDisposed);
    }

    [Fact]
    public async Task OpenConnectionAsync_TokenAlreadyCanceled_DoesNotListTheInstances()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var factory = CreateFactory(getInstances: () => throw new UnreachableException());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => factory.OpenConnectionAsync("localhost:51000", "Sales", cancellation.Token));
    }

    // A caller that stopped waiting would never dispose the connection.
    [Fact]
    public async Task OpenConnectionAsync_CanceledWhileConnecting_ClosesTheConnectionAndThrows()
    {
        using var cancellation = new CancellationTokenSource();
        _instances = [Instance(new IPEndPoint(IPAddress.Loopback, 51000))];
        _databases.Add(("8f3c1d2e", "8f3c1d2e"));
        var factory = CreateFactory(connect: (server, connectionString) =>
        {
            Connect(server, connectionString);
            cancellation.Cancel();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => factory.OpenConnectionAsync("localhost:51000", "8f3c1d2e", cancellation.Token));

        Assert.True(_isServerDisposed);
    }

    // The client library itself connects here, with the connection string of the factory, to a listener that resets
    // the connection, as an Analysis Services instance that ends while the host connects to it.
    [Fact]
    public async Task OpenConnectionAsync_InstanceThatResetsTheConnection_ThrowsModelConnectionFailedWithTheLibraryError()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var endPoint = (IPEndPoint)listener.LocalEndpoint;
        var resetting = ResetAsync(listener);
        _instances = [Instance(endPoint)];
        var factory = CreateFactory(connect: static (server, connectionString) => server.Connect(connectionString));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => factory.OpenConnectionAsync($"localhost:{endPoint.Port}", "Sales", TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ModelConnectionFailed, exception.Code);
        Assert.IsType<ConnectionException>(exception.InnerException);
        await resetting;

        static async Task ResetAsync(TcpListener listener)
        {
            using var client = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
            client.LingerState = new LingerOption(true, 0);
        }
    }

    // On the XMLA endpoint, the ID of the model's database is the ID of the model, which a rename doesn't change, and
    // another model can have the name that the list gives.
    [Fact]
    public async Task OpenSemanticModelConnectionAsync_ModelOnTheXmlaEndpoint_ConnectsToItsWorkspaceWithTheAccessToken()
    {
        SetModels(Model(SemanticModelAccess.XmlaEndpoint) with { WorkspaceName = "Finance & Co/2026" });
        _databases.Add(("other-model-id", "Sales"));
        _databases.Add((ModelId, "Sales renamed"));

        using var connection = await OpenSemanticModelConnectionAsync(ModelId.ToUpperInvariant());

        Assert.Equal(ModelId, connection.Database.ID);
        var (connectionString, accessToken) = Assert.Single(_connections);
        Assert.Equal(
            "Data Source=powerbi://cluster.bravo.test/v1.0/myorg/Finance%20%26%20Co%2F2026;Connect Timeout=60;Application Name=Bravo;Initial Catalog=Sales",
            connectionString);
        Assert.Equal("test-access-token", accessToken.Token);
        Assert.Equal(s_expiresOn, accessToken.ExpirationTime);
        await _semanticModelSource.Received(1).GetSemanticModelsAsync(_profile, Arg.Any<CancellationToken>());
    }

    // The client library asks for a new token shortly before the token of the connection expires.
    [Fact]
    public async Task OpenSemanticModelConnectionAsync_TokenAboutToExpire_IsReplacedWithATokenThatTheCredentialRefreshed()
    {
        SetModels(Model(SemanticModelAccess.XmlaEndpoint));
        _databases.Add((ModelId, "Sales"));
        AccessToken refreshed = default;
        var factory = CreateFactory(connect: (server, connectionString) =>
        {
            Connect(server, connectionString);
            refreshed = server.OnAccessTokenExpired(server.AccessToken);
        });

        using var connection = await factory.OpenSemanticModelConnectionAsync(ModelId, TestContext.Current.CancellationToken);

        Assert.Equal("refreshed-access-token", refreshed.Token);
        Assert.Equal(s_refreshedExpiresOn, refreshed.ExpirationTime);
        await _credential.Received(1).RefreshAccessTokenAsync(Arg.Is<CancellationToken>(token => !token.CanBeCanceled));
    }

    // Whether the library wraps the exception of the callback isn't documented.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpenSemanticModelConnectionAsync_TokenThatCannotBeRefreshed_ThrowsTheErrorOfTheCredential(bool isWrappedByTheLibrary)
    {
        var signInRequired = new BravoException(ErrorCode.SignInRequired, "The account must sign in again.");
        _credential.RefreshAccessTokenAsync(Arg.Any<CancellationToken>()).ThrowsAsync(signInRequired);
        SetModels(Model(SemanticModelAccess.XmlaEndpoint));
        var factory = CreateFactory(connect: (server, _) =>
        {
            try
            {
                server.OnAccessTokenExpired(server.AccessToken);
            }
            catch (BravoException exception) when (isWrappedByTheLibrary)
            {
                throw new ConnectionException("The token couldn't be refreshed.", exception);
            }
        });

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => factory.OpenSemanticModelConnectionAsync(ModelId, TestContext.Current.CancellationToken));

        Assert.Same(signInRequired, exception);
    }

    [Fact]
    public async Task OpenSemanticModelConnectionAsync_LiveConnectionToAnOnPremisesServer_ConnectsWithTheWindowsIdentity()
    {
        SetModels(Model(SemanticModelAccess.OnPremisesAnalysisServices) with
        {
            OnPremisesServerName = "server01\\tabular",
            OnPremisesDatabaseName = "Sales Model",
        });
        _databases.Add(("Sales Model", "Sales Model"));

        using var connection = await OpenSemanticModelConnectionAsync(ModelId);

        var (connectionString, accessToken) = Assert.Single(_connections);
        Assert.Equal("Data Source=server01\\tabular;Connect Timeout=15;Application Name=Bravo;Integrated Security=SSPI", connectionString);
        Assert.Null(accessToken.Token);
        await _credential.DidNotReceive().GetAccessTokenAsync(Arg.Any<CancellationToken>());
    }

    // The web UI shows the message, and the ID comes from the request, so the message doesn't contain it.
    [Fact]
    public async Task OpenSemanticModelConnectionAsync_ModelThatTheServiceDoesNotList_ThrowsSemanticModelNotFound()
    {
        SetModels(Model(SemanticModelAccess.XmlaEndpoint));

        var exception = await Assert.ThrowsAsync<BravoException>(() => OpenSemanticModelConnectionAsync("22222222-aaaa-bbbb-cccc-000000000002"));

        Assert.Equal(ErrorCode.SemanticModelNotFound, exception.Code);
        Assert.DoesNotContain("22222222", exception.Message, StringComparison.Ordinal);
        Assert.Empty(_connections);
    }

    [Theory]
    [InlineData(SemanticModelAccess.AzureAnalysisServices, "Finance", null, null)]
    [InlineData(SemanticModelAccess.ServiceOnly, "Finance", null, null)]
    [InlineData(SemanticModelAccess.XmlaEndpoint, null, null, null)]
    [InlineData(SemanticModelAccess.OnPremisesAnalysisServices, "Finance", null, "Sales")]
    [InlineData(SemanticModelAccess.OnPremisesAnalysisServices, "Finance", "server01", null)]
    [InlineData(SemanticModelAccess.OnPremisesAnalysisServices, "Finance", "", "Sales")]
    [InlineData(SemanticModelAccess.OnPremisesAnalysisServices, "Finance", "powerbi://api.powerbi.com/v1.0/myorg/Sales", "Sales")]
    public async Task OpenSemanticModelConnectionAsync_ModelThatTheApplicationCannotOpen_ThrowsSemanticModelConnectionNotSupported(
        SemanticModelAccess access,
        string? workspaceName,
        string? serverName,
        string? databaseName)
    {
        SetModels(Model(access) with
        {
            WorkspaceName = workspaceName,
            OnPremisesServerName = serverName,
            OnPremisesDatabaseName = databaseName,
        });

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => OpenSemanticModelConnectionAsync(ModelId));

        Assert.Equal(ErrorCode.SemanticModelConnectionNotSupported, exception.Code);
        Assert.Empty(_connections);
        await _credential.DidNotReceive().GetAccessTokenAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OpenSemanticModelConnectionAsync_NoAccountSignedIn_ThrowsSignInRequiredWithoutReadingTheList()
    {
        var signInRequired = new BravoException(ErrorCode.SignInRequired, "No account is signed in.");
        var factory = CreateFactory(getRequiredProfile: () => throw signInRequired);

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => factory.OpenSemanticModelConnectionAsync(ModelId, TestContext.Current.CancellationToken));

        Assert.Same(signInRequired, exception);
        await _semanticModelSource.DidNotReceive().GetSemanticModelsAsync(Arg.Any<PowerBIProfile>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OpenSemanticModelConnectionAsync_AccessTokenThatCannotBeAcquired_ThrowsTheErrorOfTheCredentialWithoutConnecting()
    {
        var signInRequired = new BravoException(ErrorCode.SignInRequired, "The account must sign in again.");
        _credential.GetAccessTokenAsync(Arg.Any<CancellationToken>()).ThrowsAsync(signInRequired);
        SetModels(Model(SemanticModelAccess.XmlaEndpoint));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => OpenSemanticModelConnectionAsync(ModelId));

        Assert.Same(signInRequired, exception);
        Assert.Empty(_connections);
    }

    [Fact]
    public async Task OpenSemanticModelConnectionAsync_CanceledWhileTheAccessTokenIsAcquired_DoesNotConnect()
    {
        using var cancellation = new CancellationTokenSource();
        _credential.GetAccessTokenAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            cancellation.Cancel();
            return new PowerBIAccessToken("test-access-token", s_expiresOn);
        });
        SetModels(Model(SemanticModelAccess.XmlaEndpoint));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateFactory().OpenSemanticModelConnectionAsync(ModelId, cancellation.Token));

        Assert.Empty(_connections);
    }

    [Theory]
    [InlineData(HttpRequestError.NameResolutionError, null, ErrorCode.ServerUnreachable)]
    [InlineData(HttpRequestError.ConnectionError, null, ErrorCode.ServerUnreachable)]
    [InlineData(HttpRequestError.SecureConnectionError, null, ErrorCode.SecureConnectionFailed)]
    [InlineData(HttpRequestError.ProxyTunnelError, HttpStatusCode.ProxyAuthenticationRequired, ErrorCode.ProxyAuthenticationRequired)]
    [InlineData(HttpRequestError.ProxyTunnelError, HttpStatusCode.Forbidden, ErrorCode.ProxyConnectionRefused)]
    public void CreateFailure_RequestThatDidNotReachItsServer_ReturnsTheNetworkErrorForTheHostOfTheDataSource(
        HttpRequestError requestError,
        HttpStatusCode? status,
        ErrorCode expected)
    {
        var request = new HttpRequestException(requestError, "The request failed.", inner: null, statusCode: status);
        var failure = new ConnectionException("A connection can't be made.", new WebException("Wrapped.", request));

        var error = TabularConnectionFactory.CreateFailure(failure, XmlaEndpointAddress);

        Assert.Equal(expected, error.Code);
        Assert.Contains("cluster.bravo.test", error.Message, StringComparison.Ordinal);
    }

    // A failure of a local Analysis Services instance has no network error code, because its server name isn't an
    // address, and a token that the service rejects has none either.
    [Fact]
    public void CreateFailure_OtherFailure_ReturnsModelConnectionFailedWithTheLibraryException()
    {
        (string DataSource, Exception Cause)[] failures =
        [
            (XmlaEndpointAddress, new HttpRequestException(HttpRequestError.InvalidResponse, "The response isn't valid.")),
            (XmlaEndpointAddress, new WebException("The remote server returned an error: (403) Forbidden.")),
            ("localhost:51000", new SocketException(10061)),
            ("127.0.0.1:51000", new HttpRequestException(HttpRequestError.ConnectionError, "The connection failed.")),
        ];

        foreach (var (dataSource, cause) in failures)
        {
            var failure = new ConnectionException("A connection can't be made.", cause);

            var error = TabularConnectionFactory.CreateFailure(failure, dataSource);

            Assert.Equal(ErrorCode.ModelConnectionFailed, error.Code);
            Assert.Same(failure, error.InnerException);
        }
    }

    // The InnerException property of an AggregateException is only the first of its inner exceptions.
    [Fact]
    public void CreateFailure_BravoExceptionOrMsalExceptionAfterTheFirstInnerExceptionOfAnAggregate_IsFound()
    {
        var signInRequired = new BravoException(ErrorCode.SignInRequired, "The account must sign in again.");
        var msalException = new MsalClientException("authentication_canceled", "Canceled for user@bravo.test.");

        var bravoFailure = TabularConnectionFactory.CreateFailure(
            new AggregateException(new ConnectionException("The connection failed."), signInRequired), XmlaEndpointAddress);
        var msalFailure = TabularConnectionFactory.CreateFailure(
            new AggregateException(new ConnectionException("The connection failed."), msalException), XmlaEndpointAddress);

        Assert.Same(signInRequired, bravoFailure);
        Assert.Equal(ErrorCode.ModelConnectionFailed, msalFailure.Code);
        Assert.Null(msalFailure.InnerException);
    }

    // The message of an MsalException can contain the response of Microsoft Entra ID, which names the account.
    [Fact]
    public void CreateFailure_MsalExceptionInsideTheLibraryException_ReturnsModelConnectionFailedWithoutAnInnerException()
    {
        var failure = new ConnectionException(
            "A connection can't be made.", new MsalClientException("authentication_canceled", "Canceled for user@bravo.test."));

        var error = TabularConnectionFactory.CreateFailure(failure, XmlaEndpointAddress);

        Assert.Equal(ErrorCode.ModelConnectionFailed, error.Code);
        Assert.Null(error.InnerException);
        Assert.DoesNotContain("user@bravo.test", error.ToString(), StringComparison.Ordinal);
    }

    // The two exceptions that PowerBIDesktopInstance.GetInstances documents.
    private static Exception CreateWindowsFailure(bool isProcessSnapshotFailure)
    {
        var error = new Win32Exception(1450);

        return isProcessSnapshotFailure ? new InvalidOperationException("Couldn't get process information.", error) : error;
    }

    private static PowerBIDesktopInstance Instance(IPEndPoint endPoint)
    {
        return new PowerBIDesktopInstance
        {
            ProcessId = 9188,
            ReportName = "Sales",
            AnalysisServicesProcessId = 35600,
            AnalysisServicesEndPoint = endPoint,
        };
    }

    private static SemanticModel Model(SemanticModelAccess access)
    {
        return new SemanticModel
        {
            Id = ModelId,
            Name = "Sales",
            WorkspaceName = "Finance",
            Endorsement = SemanticModelEndorsement.None,
            Access = access,
        };
    }

    private void SetModels(params SemanticModel[] models)
    {
        _semanticModelSource.GetSemanticModelsAsync(_profile, Arg.Any<CancellationToken>()).Returns(models);
    }

    private Task<ITabularConnection> OpenConnectionAsync(string serverName, string databaseName)
    {
        return CreateFactory().OpenConnectionAsync(serverName, databaseName, TestContext.Current.CancellationToken);
    }

    private Task<ITabularConnection> OpenSemanticModelConnectionAsync(string semanticModelId)
    {
        return CreateFactory().OpenSemanticModelConnectionAsync(semanticModelId, TestContext.Current.CancellationToken);
    }

    private TabularConnectionFactory CreateFactory(
        Func<PowerBIProfile>? getRequiredProfile = null,
        Func<IReadOnlyList<PowerBIDesktopInstance>>? getInstances = null,
        Action<Server, string>? connect = null)
    {
        return new TabularConnectionFactory(
            _activatedServers,
            getRequiredProfile ?? (() => _profile),
            _semanticModelSource,
            getInstances ?? (() => _instances),
            connect ?? Connect);
    }

    // Stands in for Server.Connect: records the connection, and gives the server the databases of the test, which the
    // Tabular Object Model can create without a connection.
    private void Connect(Server server, string connectionString)
    {
        _connections.Add((connectionString, server.AccessToken));
        server.Disposed += (_, _) => _isServerDisposed = true;
        foreach (var (id, name) in _databases)
        {
            server.Databases.Add(new Database { ID = id, Name = name });
        }
    }
}
