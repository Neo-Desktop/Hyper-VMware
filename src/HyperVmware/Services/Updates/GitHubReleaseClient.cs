using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace HyperVmware.Services.Updates;

/// <summary>
/// Gives the list of releases.
/// </summary>
public interface IReleaseSource
{
    /// <summary>
    /// Reads the newest releases.
    /// </summary>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The releases, newest first.</returns>
    /// <exception cref="UpdateCheckException">The releases cannot be read.</exception>
    Task<IReadOnlyList<ReleaseInfo>> GetReleasesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The update check could not read the releases. The message can be shown to the user.
/// </summary>
public sealed class UpdateCheckException : Exception
{
    /// <summary>
    /// Makes the exception.
    /// </summary>
    /// <param name="message">The message for the user.</param>
    /// <param name="inner">The cause, or null.</param>
    public UpdateCheckException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>
/// Reads the releases of the project from the GitHub REST API. No sign-in is necessary.
/// </summary>
/// <remarks>
/// GitHub lets a computer send 60 requests each hour without a sign-in. The application checks at most one time each day,
/// and when the user clicks "Check Now", so the limit is not a problem in normal use.
/// </remarks>
public sealed class GitHubReleaseClient : IReleaseSource
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly HttpClient _http;
    private readonly string _url;
    private readonly string _userAgent;

    /// <summary>
    /// Makes a client.
    /// </summary>
    /// <param name="http">The HTTP client. The caller owns it.</param>
    /// <param name="currentVersion">The running version, for the User-Agent header that GitHub requires.</param>
    /// <param name="url">The address of the release list. Null for <see cref="ProjectLinks.ReleasesApi"/>.</param>
    public GitHubReleaseClient(HttpClient http, AppVersion currentVersion, string? url = null)
    {
        _http = http;
        _url = url ?? ProjectLinks.ReleasesApi;
        _userAgent = $"HyperVmware/{currentVersion}";
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ReleaseInfo>> GetReleasesAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        using var request = new HttpRequestMessage(HttpMethod.Get, _url);
        request.Headers.UserAgent.ParseAdd(_userAgent);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        try
        {
            using HttpResponseMessage response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                throw new UpdateCheckException("GitHub refused the request because too many requests came from this network. Try again in one hour.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new UpdateCheckException($"GitHub sent an error ({(int)response.StatusCode} {response.ReasonPhrase}). Try again later.");
            }

            await using Stream stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            return await ParseAsync(stream, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpdateCheckException("GitHub did not answer in time. Make sure that this computer is connected to the internet.", ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new UpdateCheckException("Cannot connect to GitHub. Make sure that this computer is connected to the internet.", ex);
        }
        catch (JsonException ex)
        {
            throw new UpdateCheckException("GitHub sent data that the application cannot read.", ex);
        }
    }

    /// <summary>
    /// Reads a release list in the JSON form of the GitHub REST API. Items without a tag are ignored.
    /// </summary>
    /// <param name="json">The JSON stream: an array of release objects.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The releases, in the order of the stream.</returns>
    /// <exception cref="JsonException">The stream is not a JSON array.</exception>
    public static async Task<IReadOnlyList<ReleaseInfo>> ParseAsync(Stream json, CancellationToken cancellationToken = default)
    {
        using JsonDocument document = await JsonDocument.ParseAsync(json, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("The release list is not a JSON array.");
        }

        var releases = new List<ReleaseInfo>(document.RootElement.GetArrayLength());
        foreach (JsonElement item in document.RootElement.EnumerateArray())
        {
            string? tag = ReadString(item, "tag_name");
            if (string.IsNullOrWhiteSpace(tag))
            {
                continue;
            }

            releases.Add(new ReleaseInfo(
                tag,
                ReadString(item, "name") ?? tag,
                ReadBool(item, "prerelease"),
                ReadBool(item, "draft"),
                item.TryGetProperty("published_at", out JsonElement published) && published.ValueKind == JsonValueKind.String
                    && published.TryGetDateTimeOffset(out DateTimeOffset at) ? at : null,
                ReadString(item, "html_url") ?? $"{ProjectLinks.Releases}/tag/{Uri.EscapeDataString(tag)}",
                ReadString(item, "target_commitish"),
                ReadAssets(item)));
        }

        return releases;
    }

    /// <summary>
    /// Reads the files of one release.
    /// </summary>
    /// <param name="release">The release object.</param>
    /// <returns>The files with a name and a download address.</returns>
    private static IReadOnlyList<ReleaseAsset> ReadAssets(JsonElement release)
    {
        if (!release.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<ReleaseAsset>();
        }

        var list = new List<ReleaseAsset>(assets.GetArrayLength());
        foreach (JsonElement asset in assets.EnumerateArray())
        {
            if (ReadString(asset, "name") is { Length: > 0 } name && ReadString(asset, "browser_download_url") is { Length: > 0 } url)
            {
                list.Add(new ReleaseAsset(name, url));
            }
        }

        return list;
    }

    /// <summary>
    /// Reads a string property.
    /// </summary>
    /// <param name="element">The object.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The value, or null when the property is missing or is not a string.</returns>
    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>
    /// Reads a Boolean property.
    /// </summary>
    /// <param name="element">The object.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The value, or false when the property is missing or is not a Boolean.</returns>
    private static bool ReadBool(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;
}
