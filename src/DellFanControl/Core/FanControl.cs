using System;
using System.Threading;
using System.Threading.Tasks;

namespace DellFanControl;

public sealed record FanApplyResult(bool Ok, bool AutoRestored, string Error);

public sealed partial class IpmiClient
{
    private static string[] AutoCommand() => ["raw", "0x30", "0x30", "0x01", "0x01"];

    public Task<IpmiResult> RestoreAutoModeAsync(CancellationToken ct = default)
        => RunAsync(AutoCommand(), ct);

    // Hold the same connection and gate through both writes and any recovery.
    // A lost response can mean the BMC switched modes even if the first command failed.
    public Task<FanApplyResult> ApplyFixedAsync(int percent, int? selector = null)
    {
        if (percent is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(percent));
        if (selector is < 0 or > 15) throw new ArgumentOutOfRangeException(nameof(selector));

        return WithConnectionAsync(async connection =>
        {
            async Task<string> WriteAsync(string[] args)
            {
                try
                {
                    var result = await SendAsync(connection, args, CancellationToken.None).ConfigureAwait(false);
                    return result.LastError;
                }
                catch (Exception ex)
                {
                    return $"ipmitool 执行异常 ({ex.GetType().Name})";
                }
            }

            string stage = "切换手动模式";
            string error = await WriteAsync(["raw", "0x30", "0x30", "0x01", "0x00"]).ConfigureAwait(false);
            if (error.Length == 0)
            {
                stage = "设置转速";
                error = await WriteAsync(["raw", "0x30", "0x30", "0x02",
                    $"0x{selector ?? 255:x2}", $"0x{percent:x2}"]).ConfigureAwait(false);
            }
            if (error.Length == 0) return new FanApplyResult(true, false, "");

            string recovery = await WriteAsync(AutoCommand()).ConfigureAwait(false);
            string detail = $"{stage}失败：{error}";
            if (recovery.Length > 0) detail += $"。恢复自动控制失败：{recovery}";
            return new FanApplyResult(false, recovery.Length == 0, detail);
        }, CancellationToken.None);
    }
}
