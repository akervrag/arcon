namespace Arcon.Services;

public interface IElevationService
{
    bool IsElevated { get; }
    bool TryRestartElevated(out string? error);
}
