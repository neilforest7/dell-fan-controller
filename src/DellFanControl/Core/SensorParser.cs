using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace DellFanControl;

public sealed class SensorReading
{
    public string Name { get; set; } = "";
    public string RawValue { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Status { get; set; } = "";
    public string LowCritical { get; set; } = "";
    public string HighCritical { get; set; } = "";
    public double? Value { get; set; }

    public bool IsTemperature => Unit.Contains("degree", StringComparison.OrdinalIgnoreCase);
    public bool IsFan => Unit.Contains("RPM", StringComparison.OrdinalIgnoreCase);
    public bool IsPower => Unit.Contains("Watt", StringComparison.OrdinalIgnoreCase);
    public bool IsVoltage => Unit.Contains("Volt", StringComparison.OrdinalIgnoreCase);
    public bool IsCurrent => Unit.Contains("Amp", StringComparison.OrdinalIgnoreCase);
    public bool IsPercent => Unit.Contains("percent", StringComparison.OrdinalIgnoreCase);

    public bool IsOk => string.Equals(Status, "ok", StringComparison.OrdinalIgnoreCase);
    public bool IsNumeric => Value.HasValue;

    public string Display => Value.HasValue
        ? Value.Value.ToString("0.##", CultureInfo.InvariantCulture)
        : RawValue;
}

public sealed class FanReading
{
    public int Index { get; set; }        // 0-based
    public string Name { get; set; } = "";  // "Fan1 RPM"
    public int? Rpm { get; set; }
    public string Status { get; set; } = "";
}

/// <summary>
/// Parsers for ipmitool text output. Deliberately tolerant: ipmitool columns vary
/// between firmware versions, and a crash here used to take the whole app down.
/// </summary>
public static class SensorParser
{
    private static readonly Regex FanName = new(@"^Fan\s*#?(\d+)(?:\s+RPM)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex RpmValue = new(@"(\d+)\s*RPM", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Parses `ipmitool sensor` (10 pipe separated columns).</summary>
    public static List<SensorReading> ParseSensors(string output)
    {
        var list = new List<SensorReading>();
        if (string.IsNullOrWhiteSpace(output)) return list;

        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawLine in output.Replace("\r\n", "\n").Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || !line.Contains('|')) continue;

            var cols = line.Split('|').Select(c => c.Trim()).ToArray();
            if (cols.Length < 4) continue;

            var name = cols[0];
            if (name.Length == 0) continue;

            // duplicate sensor names ("Temp" x2) get a suffix so the grid stays readable
            if (seen.TryGetValue(name, out int n))
            {
                seen[name] = ++n;
                name = $"{name} #{n}";
            }
            else seen[name] = 1;

            var reading = new SensorReading
            {
                Name = name,
                RawValue = cols[1],
                Unit = cols.Length > 2 ? cols[2] : "",
                Status = cols.Length > 3 ? cols[3] : "",
                LowCritical = cols.Length > 5 ? cols[5] : "",
                HighCritical = cols.Length > 8 ? cols[8] : "",
            };

            if (double.TryParse(reading.RawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                reading.Value = v;

            list.Add(reading);
        }

        return list;
    }

    /// <summary>Parses `ipmitool sdr type Fan`.</summary>
    public static List<FanReading> ParseFans(string output)
    {
        var fans = new List<FanReading>();
        if (string.IsNullOrWhiteSpace(output)) return fans;

        foreach (var rawLine in output.Replace("\r\n", "\n").Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0) continue;

            var m = FanName.Match(line.Split('|')[0].Trim());
            if (!m.Success) continue;

            var cols = line.Split('|').Select(c => c.Trim()).ToArray();
            if (cols.Length < 3 || !int.TryParse(m.Groups[1].Value, out int number) || number is < 1 or > 16)
                continue;
            var rpmMatch = RpmValue.Match(cols[^1]);
            fans.Add(new FanReading
            {
                Index = number - 1,
                Name = cols[0],
                Rpm = int.TryParse(rpmMatch.Groups[1].Value, out int rpm) ? rpm : null,
                Status = cols.Length > 2 ? cols[2] : ""
            });
        }

        return fans.GroupBy(f => f.Index).Where(g => g.Count() == 1).Select(g => g.Single()).OrderBy(f => f.Index).ToList();
    }

    /// <summary>Extracts "Product Name" from `ipmitool fru` (e.g. "PowerEdge R730xd").</summary>
    public static string ParseMachineModel(string fruOutput)
    {
        if (string.IsNullOrWhiteSpace(fruOutput)) return "";
        foreach (var line in fruOutput.Replace("\r\n", "\n").Split('\n'))
        {
            int idx = line.IndexOf("Product Name", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) continue;
            int colon = line.IndexOf(':');
            if (colon < 0) continue;
            var value = line.Substring(colon + 1).Trim();
            if (value.Length > 0 && !value.Contains("Builtin", StringComparison.OrdinalIgnoreCase))
                return value;
        }
        return "";
    }

    public static string ParseFirmwareVersion(string mcInfo)
    {
        if (string.IsNullOrWhiteSpace(mcInfo)) return "";
        foreach (var line in mcInfo.Replace("\r\n", "\n").Split('\n'))
        {
            int idx = line.IndexOf("Firmware Revision", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) continue;
            int colon = line.IndexOf(':');
            if (colon >= 0) return line.Substring(colon + 1).Trim();
        }
        return "";
    }
}
