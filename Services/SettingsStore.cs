using System.Text.Json;
using Arcon.Logging;
using Arcon.Models;

namespace Arcon.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _file;
    private readonly IAppLogger _log;

    public SettingsStore(string directory, IAppLogger log)
    {
        _file = Path.Combine(directory, "settings.json");
        _log = log;
    }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_file)) return new AppSettings();
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_file)) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            _log.Warn("Не удалось прочитать настройки: " + ex.Message);
            return new AppSettings();
        }
    }

    public bool Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var tmp = _file + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(tmp, _file, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            _log.Error("Не удалось сохранить настройки", ex);
            return false;
        }
    }
}
