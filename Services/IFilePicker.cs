namespace Arcon.Services;

public interface IFilePicker
{
    // null, если пользователь отменил выбор
    string? PickExecutable(string? currentPath);
}
