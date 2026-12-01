using Microsoft.Win32;

namespace Arcon.Services;

public sealed class WpfFilePicker : IFilePicker
{
    public string? PickExecutable(string? currentPath)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите .exe",
            Filter = "Приложения (*.exe)|*.exe",
            CheckFileExists = true,
            CheckPathExists = true,
            Multiselect = false
        };

        try
        {
            var dir = string.IsNullOrWhiteSpace(currentPath) ? null : Path.GetDirectoryName(currentPath);
            if (dir != null && Directory.Exists(dir)) dialog.InitialDirectory = dir;
        }
        catch { }

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
