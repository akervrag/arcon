using Arcon.Models;

namespace Arcon.Services;

public sealed class FirewallException : Exception
{
    public FirewallException(string message, Exception? inner = null) : base(message, inner) { }
}

public interface IFirewallService
{
    Task<NetworkState> GetStateAsync(string exePath, CancellationToken ct);
    Task BlockAsync(string exePath, CancellationToken ct);
    Task UnblockAsync(string exePath, CancellationToken ct);

    // Без предварительных проверок, для короткого разрыва.
    Task BlockFastAsync(string exePath, CancellationToken ct);
    Task UnblockFastAsync(string exePath, CancellationToken ct);
}
