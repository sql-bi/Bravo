using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Bravo.Host.Hosting;
using Xunit;

namespace Bravo.Host.Tests;

/// <summary>
/// Runs the built host as a child process and holds its standard input, the way the shell does.
/// </summary>
internal sealed class HostProcess : IAsyncDisposable
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

    private readonly Process _process;
    private readonly StringBuilder _standardError = new();

    private HostProcess(Process process)
    {
        _process = process;
        _process.ErrorDataReceived += (_, e) =>
        {
            lock (_standardError)
            {
                _standardError.AppendLine(e.Data);
            }
        };
        _process.BeginErrorReadLine();
    }

    public string Token { get; private set; } = null!;

    public HttpClient Client { get; private set; } = null!;

    public string StandardError
    {
        get
        {
            lock (_standardError)
            {
                return _standardError.ToString();
            }
        }
    }

    public static async Task<HostProcess> StartAsync(params string[] args)
    {
        var fileName = OperatingSystem.IsWindows() ? "Bravo.Host.exe" : "Bravo.Host";
        var startInfo = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, fileName), args)
        {
            // Like the shell, don't start the host from its own folder. The host of a self-contained publish of the
            // tests would find its runtimeconfig.json in the working directory and start in the wrong mode.
            WorkingDirectory = Path.GetTempPath(),
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        var host = new HostProcess(Process.Start(startInfo)!);
        try
        {
            await host.ReadConnectionInfoAsync();
        }
        catch
        {
            await host.DisposeAsync();
            throw;
        }

        return host;
    }

    public void CloseStandardInput()
    {
        _process.StandardInput.Close();
    }

    public async Task<int> WaitForExitAsync()
    {
        await _process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(s_timeout);
        return _process.ExitCode;
    }

    public async Task<bool> WaitForStandardErrorAsync(string text)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!StandardError.Contains(text, StringComparison.Ordinal))
        {
            if (stopwatch.Elapsed > s_timeout)
            {
                return false;
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        return true;
    }

    public async ValueTask DisposeAsync()
    {
        Client?.Dispose();

        if (!_process.HasExited)
        {
            _process.Kill();
            await _process.WaitForExitAsync();
        }

        _process.Dispose();
    }

    private async Task ReadConnectionInfoAsync()
    {
        var line = await _process.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken)
            .AsTask().WaitAsync(s_timeout);
        Assert.True(line is not null, $"The host exited before it wrote its connection line. {StandardError}");

        var connection = JsonSerializer.Deserialize<HostConnectionInfo>(line, JsonSerializerOptions.Web)!;
        Token = connection.Token;
        Client = HostFixture.CreateClient(connection, withToken: true);
    }
}
