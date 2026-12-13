using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DellFanControl;

public sealed class PresetDto
{
    public string Name { get; set; } = "";
    public int All { get; set; }
}

/// <summary>Persisted application settings (%APPDATA%\DellFanControl\settings.json).</summary>
public sealed class AppSettings
{
    public string Host { get; set; } = "";
    public string User { get; set; } = "root";
    [JsonIgnore] public string Password { get; set; } = "";
    public bool SavePassword { get; set; }

    /// <summary>DPAPI blob, this is what actually lands on disk.</summary>
    public string PasswordProtected { get; set; } = "";

    public string Interface { get; set; } = "lanplus";
    public int Port { get; set; } = 623;
    public int TimeoutSeconds { get; set; } = 25;
    public int RefreshSeconds { get; set; } = 10;

    public bool AutoPoll { get; set; } = true;
    public List<PresetDto> Presets { get; set; } = DefaultPresets();

    // ---- persistence -------------------------------------------------

    private static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DellFanControl");

    public static string FilePath => Path.Combine(Dir, "settings.json");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static AppSettings Load()
    {
        AppSettings s = null;
        try
        {
            if (File.Exists(FilePath))
                s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOpts);
        }
        catch (Exception ex)
        {
            Log.Error("读取配置文件失败，使用默认设置", ex);
        }

        s ??= new AppSettings();
        if (s.SavePassword && !string.IsNullOrWhiteSpace(s.Host))
            s.Password = Dpapi.Unprotect(s.PasswordProtected);
        s.Presets ??= DefaultPresets();
        s.Presets.RemoveAll(p => p == null || string.IsNullOrWhiteSpace(p.Name) || p.All is < 1 or > 100);
        s.Clamp();
        return s;
    }

    public bool Save()
    {
        try
        {
            Clamp();
            PasswordProtected = SavePassword && !string.IsNullOrEmpty(Password) ? Dpapi.Protect(Password) : "";
            Directory.CreateDirectory(Dir);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOpts));
            File.Move(tmp, FilePath, true);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("保存配置失败", ex);
            return false;
        }
    }

    public void Clamp()
    {
        if (Interface is not ("lanplus" or "lan")) Interface = "lanplus";
        Port = ClampInt(Port, 1, 65535);
        TimeoutSeconds = ClampInt(TimeoutSeconds, 5, 180);
        RefreshSeconds = ClampInt(RefreshSeconds, 3, 300);
    }

    private static int ClampInt(int v, int lo, int hi) => v < lo ? lo : (v > hi ? hi : v);

    public static List<PresetDto> DefaultPresets() => new()
    {
        new PresetDto { Name = "静音", All = 15 },
        new PresetDto { Name = "均衡", All = 35 },
        new PresetDto { Name = "性能", All = 60 },
        new PresetDto { Name = "满载", All = 100 },
    };
}
