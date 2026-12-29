using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using SolixTaskbar.Core;

namespace SolixTaskbar.Services;

public sealed record UpdateCheckResult(
    bool Success,
    bool UpdateAvailable,
    string LatestVersion,
    string Message,
    string? DownloadUrl);

/// <summary>
/// On-demand update checker using built-in HttpClient (zero background network polling).
/// Checks a GitHub Releases API endpoint when AppConstants.UpdateReleaseApiUrl is configured.
/// </summary>
public sealed class UpdateService : IDisposable
{
    private readonly ILoggerService _logger;
    private readonly HttpClient _httpClient;

    public UpdateService(ILoggerService logger)
    {
        _logger = logger;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd($"SolixTaskbar/{AppConstants.AppVersion}");
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(AppConstants.UpdateReleaseApiUrl))
        {
            return new UpdateCheckResult(
                Success: true,
                UpdateAvailable: false,
                LatestVersion: AppConstants.AppVersion,
                Message: $"You are running v{AppConstants.AppVersion} (no remote update feed configured yet).",
                DownloadUrl: null);
        }

        try
        {
            using var response = await _httpClient
                .GetAsync(AppConstants.UpdateReleaseApiUrl, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(
                    false, false, AppConstants.AppVersion,
                    $"Update server returned {(int)response.StatusCode}. Please try again later.",
                    null);
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var tag = root.TryGetProperty("tag_name", out var tagProp)
                ? tagProp.GetString()?.Trim().Trim('v', 'V') ?? AppConstants.AppVersion
                : AppConstants.AppVersion;

            var htmlUrl = root.TryGetProperty("html_url", out var urlProp)
                ? urlProp.GetString()
                : null;

            if (Version.TryParse(tag, out var latest)
                && Version.TryParse(AppConstants.AppVersion, out var current)
                && latest > current)
            {
                return new UpdateCheckResult(
                    true, true, tag,
                    $"New update available: v{tag} (current: v{AppConstants.AppVersion}).",
                    htmlUrl);
            }

            return new UpdateCheckResult(
                true, false, tag,
                $"You are up to date (v{AppConstants.AppVersion}).",
                htmlUrl);
        }
        catch (Exception ex)
        {
            _logger.Warning(nameof(UpdateService), $"Update check failed: {ex.Message}");
            return new UpdateCheckResult(
                false, false, AppConstants.AppVersion,
                "Could not reach update server. Check your internet connection.",
                null);
        }
    }

    public static void OpenDownloadUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)
            || (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                && !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch
        {
            // Ignore browser launch failures safely.
        }
    }

    public void Dispose() => _httpClient.Dispose();
}

