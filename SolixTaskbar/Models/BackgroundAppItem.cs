using System.Windows.Media;

namespace SolixTaskbar.Models;

/// <summary>
/// Represents a user-facing background app detected safely via process inspection
/// (no Explorer memory injection).
/// </summary>
public sealed class BackgroundAppItem
{
    public string Name { get; init; } = string.Empty;
    public string ExecutablePath { get; init; } = string.Empty;
    public ImageSource? IconSource { get; init; }
}

