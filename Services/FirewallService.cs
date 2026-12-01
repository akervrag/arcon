using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using Arcon.Logging;
using Arcon.Models;

namespace Arcon.Services;

// Правила брандмауэра через netsh. На каждый .exe два правила Block (исходящее и входящее)
// с именем Arcon_<хэш пути>_OUT / _IN. Наличие правила проверяем по коду возврата netsh,
// а не по тексту, чтобы не зависеть от языка системы.
public sealed class FirewallService : IFirewallService
{
    private const string RulePrefix = "Arcon_";
    private static readonly string NetshPath = Path.Combine(Environment.SystemDirectory, "netsh.exe");

    private readonly ICommandRunner _runner;
    private readonly IAppLogger _log;

    public FirewallService(ICommandRunner runner, IAppLogger log)
    {
        _runner = runner;
        _log = log;
    }

    public async Task<NetworkState> GetStateAsync(string exePath, CancellationToken ct)
    {
        var (outName, inName) = GetRuleNames(exePath);
        bool hasOut = await RuleExistsAsync(outName, ct);
        bool hasIn = await RuleExistsAsync(inName, ct);

        return (hasOut, hasIn) switch
        {
            (true, true) => NetworkState.Blocked,
            (false, false) => NetworkState.Allowed,
            _ => NetworkState.PartiallyBlocked
        };
    }

    public async Task BlockAsync(string exePath, CancellationToken ct)
    {
        var (outName, inName) = GetRuleNames(exePath);

        // чистим старые правила, чтобы не плодить дубли
        await DeleteRuleAsync(outName, ct);
        await DeleteRuleAsync(inName, ct);

        await AddRuleAsync(outName, "out", exePath, ct);
        try
        {
            await AddRuleAsync(inName, "in", exePath, ct);
        }
        catch
        {
            try { await DeleteRuleAsync(outName, CancellationToken.None); }
            catch (Exception rollbackEx) { _log.Error("Не удалось откатить исходящее правило", rollbackEx); }
            throw;
        }
        _log.Info($"Правила созданы: {exePath}");
    }

    public async Task UnblockAsync(string exePath, CancellationToken ct)
    {
        var (outName, inName) = GetRuleNames(exePath);
        await DeleteRuleAsync(outName, ct);
        await DeleteRuleAsync(inName, ct);
        _log.Info($"Правила удалены: {exePath}");
    }

    // Исходящее правило первым: именно оно рвёт соединение.
    public async Task BlockFastAsync(string exePath, CancellationToken ct)
    {
        var (outName, inName) = GetRuleNames(exePath);
        await AddRuleAsync(outName, "out", exePath, ct);
        await AddRuleAsync(inName, "in", exePath, ct);
    }

    // Исходящее правило снимаем первым, чтобы соединение вернулось раньше.
    public async Task UnblockFastAsync(string exePath, CancellationToken ct)
    {
        var (outName, inName) = GetRuleNames(exePath);
        await DeleteRuleFastAsync(outName, ct);
        await DeleteRuleFastAsync(inName, ct);
    }

    private async Task<bool> RuleExistsAsync(string name, CancellationToken ct)
    {
        var r = await RunNetshAsync(ct, "advfirewall", "firewall", "show", "rule", $"name={name}");
        return r.ExitCode == 0;
    }

    private async Task AddRuleAsync(string name, string direction, string exePath, CancellationToken ct)
    {
        var r = await RunNetshAsync(ct, "advfirewall", "firewall", "add", "rule",
            $"name={name}",
            $"dir={direction}",
            "action=block",
            $"program={exePath}",
            "enable=yes",
            "profile=any",
            $"description=Arcon: {exePath}");

        if (r.ExitCode != 0)
            throw new FirewallException($"Не удалось создать правило (код {r.ExitCode}). {Shorten(r.Output)}");
    }

    private async Task DeleteRuleAsync(string name, CancellationToken ct)
    {
        // netsh возвращает ошибку и когда правила нет, поэтому результат проверяем отдельно
        await RunNetshAsync(ct, "advfirewall", "firewall", "delete", "rule", $"name={name}");

        if (await RuleExistsAsync(name, ct))
            throw new FirewallException($"Не удалось удалить правило {name}. Проверьте права администратора.");
    }

    private async Task DeleteRuleFastAsync(string name, CancellationToken ct)
    {
        var r = await RunNetshAsync(ct, "advfirewall", "firewall", "delete", "rule", $"name={name}");
        if (r.ExitCode != 0 && await RuleExistsAsync(name, ct))
            throw new FirewallException($"Не удалось удалить правило {name}.");
    }

    private async Task<CommandResult> RunNetshAsync(CancellationToken ct, params string[] args)
    {
        try
        {
            var result = await _runner.RunAsync(NetshPath, args, ct, TimeSpan.FromSeconds(30));
            if (result.TimedOut)
                throw new FirewallException("netsh не ответил за 30 секунд.");
            return result;
        }
        catch (Win32Exception ex)
        {
            throw new FirewallException("Не удалось запустить netsh.exe: " + ex.Message, ex);
        }
    }

    private static (string Out, string In) GetRuleNames(string exePath)
    {
        var full = Path.GetFullPath(exePath).ToLowerInvariant();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full)))[..12];
        var baseName = $"{RulePrefix}{hash}";
        return ($"{baseName}_OUT", $"{baseName}_IN");
    }

    private static string Shorten(string text) =>
        string.IsNullOrWhiteSpace(text) ? string.Empty : (text.Length <= 300 ? text : text[..300] + "...");
}
