using System.Windows.Media;
using SolixTaskbar.Core;

namespace SolixTaskbar.Models;

/// <summary>
/// Represents an active or minimized top-level Windows application.
/// </summary>
public sealed class RunningWindowItem : ObservableObject
{
    public IntPtr Handle { get; init; }
    public string Title { get; init; } = string.Empty;
    public string ExecutablePath { get; init; } = string.Empty;
    public bool IsMinimized { get; init; }
    public ImageSource? IconSource { get; init; }
}

