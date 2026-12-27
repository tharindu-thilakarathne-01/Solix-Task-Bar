using System.Diagnostics;
using System.Text.RegularExpressions;
using SolixTaskbar.Core;
using SolixTaskbar.Models;

namespace SolixTaskbar.Services;

/// <summary>
/// Lightweight on-demand Wi-Fi scanner and connector using built-in Windows netsh wlan.
/// Never stores or accesses Wi-Fi passwords; zero background polling.
/// </summary>
public sealed partial class WifiService
{
    private readonly ILoggerService _logger;

    public WifiService(ILoggerService logger)
    {
        _logger = logger;
    }

    public async Task<(string? ConnectedSsid, IReadOnlyList<WifiNetworkItem> Networks)> ScanAsync(
        CancellationToken cancellationToken = default)
    {
        var interfaceOutput = await RunNetshAsync("wlan show interfaces", cancellationToken).ConfigureAwait(false);
        var networksOutput = await RunNetshAsync("wlan show networks mode=bssid", cancellationToken).ConfigureAwait(false);

        var connectedSsid = ParseConnectedSsid(interfaceOutput);
        var connectedSignal = ParseConnectedSignal(interfaceOutput);

        var map = new Dictionary<string, WifiNetworkItem>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(connectedSsid))
        {
            map[connectedSsid] = new WifiNetworkItem
            {
                Ssid = connectedSsid,
                SignalPercent = connectedSignal,
                Security = "Secured",
                IsConnected = true
            };
        }

        var blocks = Regex.Split(networksOutput, @"(?m)^SSID\s+\d+\s*:\s*");
        foreach (var block in blocks.Skip(1))
        {
            var lines = block.Split('\n', StringSplitOptions.TrimEntries);
            if (lines.Length == 0)
            {
                continue;
            }

            var ssid = lines[0].Trim();
            if (string.IsNullOrWhiteSpace(ssid))
            {
                continue;
            }

            var security = "Open";
            var signal = 0;

            foreach (var line in lines.Skip(1))
            {
                if (line.StartsWith("Authentication", StringComparison.OrdinalIgnoreCase))
                {
                    var idx = line.IndexOf(':');
                    if (idx >= 0)
                    {
                        var val = line[(idx + 1)..].Trim();
                        security = val.Contains("Open", StringComparison.OrdinalIgnoreCase) ? "Open" : val;
                    }
                }
                else if (line.StartsWith("Signal", StringComparison.OrdinalIgnoreCase))
                {
                    var match = DigitsRegex().Match(line);
                    if (match.Success && int.TryParse(match.Value, out var parsed))
                    {
                        signal = Math.Max(signal, parsed);
                    }
                }
            }

            var isConnected = connectedSsid is not null && ssid.Equals(connectedSsid, StringComparison.OrdinalIgnoreCase);
            if (isConnected)
            {
                map[ssid] = new WifiNetworkItem
                {
                    Ssid = ssid,
                    SignalPercent = Math.Max(signal, connectedSignal),
                    Security = security,
                    IsConnected = true
                };
            }
            else if (!map.TryGetValue(ssid, out var existing) || signal > existing.SignalPercent)
            {
                map[ssid] = new WifiNetworkItem
                {
                    Ssid = ssid,
                    SignalPercent = signal,
                    Security = security,
                    IsConnected = false
                };
            }
        }

        var ordered = map.Values
            .OrderByDescending(n => n.IsConnected)
            .ThenByDescending(n => n.SignalPercent)
            .ThenBy(n => n.Ssid, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return (connectedSsid, ordered);
    }

    public async Task<(bool Success, string Message)> ConnectAsync(string ssid)
    {
        var safeSsid = ssid.Replace("\"", string.Empty);
        var output = await RunNetshAsync($"wlan connect name=\"{safeSsid}\"").ConfigureAwait(false);
        var ok = output.Contains("completed successfully", StringComparison.OrdinalIgnoreCase);
        if (!ok)
        {
            _logger.Debug(nameof(WifiService), $"netsh connect '{ssid}': {output.Trim()}");
            return (false, "Saved profile not found or password required. Opening Windows Wi-Fi flyout...");
        }

        return (true, $"Connecting to {ssid}...");
    }

    public async Task<bool> DisconnectAsync()
    {
        var output = await RunNetshAsync("wlan disconnect").ConfigureAwait(false);
        return output.Contains("completed successfully", StringComparison.OrdinalIgnoreCase)
            || !output.Contains("error", StringComparison.OrdinalIgnoreCase);
    }

    public static void OpenSettingsUri(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
        }
        catch
        {
            // Ignore shell launch errors safely.
        }
    }

    private static string? ParseConnectedSsid(string output)
    {
        var stateConnected = output.Contains("State", StringComparison.OrdinalIgnoreCase)
            && output.Contains(": connected", StringComparison.OrdinalIgnoreCase);
        if (!stateConnected)
        {
            return null;
        }

        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("SSID", StringComparison.OrdinalIgnoreCase)
                && !line.StartsWith("BSSID", StringComparison.OrdinalIgnoreCase))
            {
                var idx = line.IndexOf(':');
                if (idx >= 0)
                {
                    var ssid = line[(idx + 1)..].Trim();
                    if (!string.IsNullOrWhiteSpace(ssid))
                    {
                        return ssid;
                    }
                }
            }
        }

        return null;
    }

    private static int ParseConnectedSignal(string output)
    {
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("Signal", StringComparison.OrdinalIgnoreCase))
            {
                var match = DigitsRegex().Match(line);
                if (match.Success && int.TryParse(match.Value, out var pct))
                {
                    return pct;
                }
            }
        }

        return 0;
    }

    private static async Task<string> RunNetshAsync(string arguments, CancellationToken cancellationToken = default)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            if (process is null)
            {
                return string.Empty;
            }

            var output = await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return output;
        }
        catch
        {
            return string.Empty;
        }
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex DigitsRegex();
}

