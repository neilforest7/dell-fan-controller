using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DellFanControl;

public sealed record IpmiResult(int ExitCode, string StdOut, string StdErr, TimeSpan Elapsed, string Payload)
{
    public bool Ok => ExitCode == 0 && string.IsNullOrWhiteSpace(StdErr);

    public string LastError => Ok ? "" :
        !string.IsNullOrWhiteSpace(StdErr) ? StdErr.Trim() :
        !string.IsNullOrWhiteSpace(StdOut) ? StdOut.Trim() : $"ipmitool 退出码 {ExitCode}";
}

public sealed class IpmiConnection
{
    public string Host { get; set; } = "";
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    public string Interface { get; set; } = "lanplus";
    public int Port { get; set; } = 623;
    public int TimeoutSeconds { get; set; } = 25;

    public bool IsUsable => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(User)
        && !string.IsNullOrEmpty(Password);

    public IpmiConnection Clone() => (IpmiConnection)MemberwiseClone();
}

public sealed partial class IpmiClient
{
    private static readonly Lazy<string> BinDir = new(EnsureBinaries);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Func<IpmiConnection, string[], CancellationToken, Task<IpmiResult>> _execute;

    public IpmiClient() : this(ExecuteAsync) { }

    internal IpmiClient(Func<IpmiConnection, string[], CancellationToken, Task<IpmiResult>> execute)
        => _execute = execute;

    public IpmiConnection Connection { get; set; } = new();
    public event Action<string> CommandExecuted;

    private static string EnsureBinaries()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DellFanControl", "bin", "ipmitool-1.8.14-dell47");
        Directory.CreateDirectory(dir);

        var asm = Assembly.GetExecutingAssembly();
        foreach (var name in asm.GetManifestResourceNames())
        {
            if (Path.GetExtension(name) is not (".dll" or ".exe")) continue;
            using var src = asm.GetManifestResourceStream(name);
            var target = Path.Combine(dir, name);
            if (File.Exists(target))
            {
                using var cached = File.OpenRead(target);
                if (SHA256.HashData(src).AsSpan().SequenceEqual(SHA256.HashData(cached))) continue;
                src.Position = 0;
            }

            using var dst = File.Create(target);
            src.CopyTo(dst);
        }
        return dir;
    }

    private static async Task<IpmiResult> ExecuteAsync(IpmiConnection connection, string[] args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(Path.Combine(BinDir.Value, "ipmitool.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = BinDir.Value,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        psi.ArgumentList.Add("-I");
        psi.ArgumentList.Add(connection.Interface);
        psi.ArgumentList.Add("-H");
        psi.ArgumentList.Add(connection.Host);
        psi.ArgumentList.Add("-U");
        psi.ArgumentList.Add(connection.User);
        if (connection.Port != 623)
        {
            psi.ArgumentList.Add("-p");
            psi.ArgumentList.Add(connection.Port.ToString(CultureInfo.InvariantCulture));
        }
        psi.ArgumentList.Add("-E");
        foreach (var arg in args) psi.ArgumentList.Add(arg);
        psi.Environment.Remove("IPMITOOL_PASSWORD");
        psi.Environment["IPMI_PASSWORD"] = connection.Password;
        psi.Environment["CYGWIN"] = "nodosfilewarning";

        var payload = string.Join(" ", args);
        using var proc = new Process { StartInfo = psi };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(connection.TimeoutSeconds, 5, 180)));
        var sw = Stopwatch.StartNew();
        ct.ThrowIfCancellationRequested();
        proc.Start();
        proc.StandardInput.Close();
        var stdout = proc.StandardOutput.ReadToEndAsync();
        var stderr = proc.StandardError.ReadToEndAsync();

        try
        {
            await proc.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (!proc.HasExited)
            {
                try { proc.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (proc.HasExited) { }
                await proc.WaitForExitAsync().ConfigureAwait(false);
            }
            await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            return new IpmiResult(-1, "", "命令超时", sw.Elapsed, payload);
        }

        string output = await stdout.ConfigureAwait(false);
        string error = await stderr.ConfigureAwait(false);
        if (proc.ExitCode != 0 || !string.IsNullOrWhiteSpace(error))
        {
            output = output.Replace(connection.Password, "***", StringComparison.Ordinal);
            error = error.Replace(connection.Password, "***", StringComparison.Ordinal);
        }
        return new IpmiResult(proc.ExitCode, output, error, sw.Elapsed, payload);
    }

    private async Task<IpmiResult> SendAsync(IpmiConnection connection, string[] args, CancellationToken ct)
    {
        var result = await _execute(connection, args, ct).ConfigureAwait(false);
        try
        {
            CommandExecuted?.Invoke($"ipmitool {result.Payload}  →  exit {result.ExitCode}, {result.Elapsed.TotalMilliseconds:F0} ms");
        }
        catch (InvalidOperationException) { /* Window closed while a read completed. */ }
        return result;
    }

    // Snapshot before queueing so a pending operation cannot switch servers.
    private async Task<T> WithConnectionAsync<T>(Func<IpmiConnection, Task<T>> operation, CancellationToken ct)
    {
        var connection = Connection.Clone();
        if (!connection.IsUsable)
            throw new InvalidOperationException("请先填写 iDRAC 地址、用户名与密码。");

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try { return await operation(connection).ConfigureAwait(false); }
        finally { _gate.Release(); }
    }

    private Task<IpmiResult> RunAsync(string[] args, CancellationToken ct)
        => WithConnectionAsync(connection => SendAsync(connection, args, ct), ct);

    public Task<IpmiResult> TestAsync(CancellationToken ct = default) => RunAsync(["mc", "info"], ct);
    public Task<IpmiResult> ReadSensorsAsync(CancellationToken ct = default) => RunAsync(["sensor"], ct);
    public Task<IpmiResult> ReadFanSensorsAsync(CancellationToken ct = default) => RunAsync(["sdr", "type", "Fan"], ct);
    public Task<IpmiResult> ReadFruAsync(CancellationToken ct = default) => RunAsync(["fru"], ct);
}
