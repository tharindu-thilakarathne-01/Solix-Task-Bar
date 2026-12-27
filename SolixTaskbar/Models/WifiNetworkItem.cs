using SolixTaskbar.Core;

namespace SolixTaskbar.Models;

public sealed class WifiNetworkItem : ObservableObject
{
    public string Ssid { get; init; } = string.Empty;
    public int SignalPercent { get; init; }
    public string Security { get; init; } = "Open";
    public bool IsConnected { get; init; }
    public bool IsSecured => !Security.Equals("Open", StringComparison.OrdinalIgnoreCase);

    public string Subtitle => IsConnected
        ? $"Connected • {Security} • {SignalPercent}%"
        : $"{Security} • Signal {SignalPercent}%";

    public string ActionLabel => IsConnected ? "Disconnect" : "Connect";
}

