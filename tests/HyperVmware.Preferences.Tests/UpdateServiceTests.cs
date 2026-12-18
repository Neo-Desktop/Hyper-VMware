using System.Net;
using System.Text;
using HyperVmware.Services.Updates;
using static HyperVmware.Preferences.Tests.AppVersionTests;

namespace HyperVmware.Preferences.Tests;

/// <summary>
/// Tests for <see cref="UpdateService"/> and the HTTP part of <see cref="GitHubReleaseClient"/>, with a fake HTTP handler.
/// </summary>
public sealed class UpdateServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// An HTTP handler that gives one fixed answer and keeps the last request.
    /// </summary>
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpResponseMessage> _answer;

        /// <summary>
        /// Makes the handler.
        /// </summary>
        /// <param name="answer">Makes the answer.</param>
        public FakeHandler(Func<HttpResponseMessage> answer) => _answer = answer;

        /// <summary>The last request.</summary>
        public HttpRequestMessage? Request { get; private set; }

        /// <summary>
        /// Keeps the request and gives the answer.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <param name="cancellationToken">Not used.</param>
        /// <returns>The answer.</returns>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(_answer());
        }
    }

    /// <summary>
    /// Makes a service with a fake handler.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="current">The running version.</param>
    /// <returns>The service.</returns>
    private static UpdateService Service(FakeHandler handler, string current = "1.0.0") =>
        new(new GitHubReleaseClient(new HttpClient(handler), V(current), "https://api.test/releases"), V(current), () => Now, "x64");

    /// <summary>A good answer gives an offer, and the request has the headers that GitHub requires.</summary>
    [Fact]
    public async Task GoodAnswerGivesOffer()
    {
        const string Json = """[{ "tag_name": "v1.1.0", "published_at": "2026-12-10T00:00:00Z", "assets": [] }]""";
        var handler = new FakeHandler(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Json, Encoding.UTF8) });

        UpdateCheckResult result = await Service(handler).CheckAsync(UpdateChannel.Stable);

        Assert.Null(result.Error);
        Assert.Equal("1.1.0", result.Offer?.VersionText);
        Assert.Equal("Version 1.1.0 is available.", result.Summary);
        Assert.Equal(Now, result.CheckedAt);
        Assert.Equal("HyperVmware/1.0.0", handler.Request?.Headers.UserAgent.ToString());
        Assert.Contains(handler.Request!.Headers.Accept, a => a.MediaType == "application/vnd.github+json");
    }

    /// <summary>No newer release gives a result without an offer and without an error.</summary>
    [Fact]
    public async Task NoNewerRelease()
    {
        var handler = new FakeHandler(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") });
        UpdateCheckResult result = await Service(handler).CheckAsync(UpdateChannel.Stable);
        Assert.Equal("You have the newest version.", result.Summary);
    }

    /// <summary>HTTP and data errors give a result with a message, not an exception.</summary>
    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "[]", "too many requests")]
    [InlineData(HttpStatusCode.InternalServerError, "[]", "500")]
    [InlineData(HttpStatusCode.OK, "<html>", "cannot read")]
    public async Task ErrorsBecomeMessages(HttpStatusCode status, string body, string expected)
    {
        var handler = new FakeHandler(() => new HttpResponseMessage(status) { Content = new StringContent(body) });

        UpdateCheckResult result = await Service(handler).CheckAsync(UpdateChannel.Stable);

        Assert.Null(result.Offer);
        Assert.Contains(expected, result.Error, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A network failure gives a message.</summary>
    [Fact]
    public async Task NetworkFailureBecomesMessage()
    {
        var handler = new FakeHandler(() => throw new HttpRequestException("no route"));
        UpdateCheckResult result = await Service(handler).CheckAsync(UpdateChannel.Stable);
        Assert.Contains("internet", result.Error);
    }

    /// <summary>A stop from the caller is not changed to a message.</summary>
    [Fact]
    public async Task CallerCancellationThrows()
    {
        var handler = new FakeHandler(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") });
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Service(handler).CheckAsync(UpdateChannel.Stable, cancel.Token));
    }
}
