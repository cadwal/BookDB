using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.UpdateCheck;
using BookDB.MetadataSources.Sources;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.Desktop.Tests.UpdateCheck;

/// <summary>
/// The GitHub channel's latest version, read from the Releases API through a scripted handler: only a published,
/// stable release with a version tag counts, and every failure is silence rather than an error.
/// </summary>
public sealed class GitHubReleaseVersionSourceTests
{
    private sealed class ScriptedHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(respond(request));
        }
    }

    private static async Task<(UpdateVersion? Version, HttpRequestMessage? Request)> AskAsync(
        Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new ScriptedHandler(respond);
        using var http = new HttpClient(handler);
        var source = new GitHubReleaseVersionSource(http, NullLogger<GitHubReleaseVersionSource>.Instance);
        var version = await source.GetLatestStableAsync(TestContext.Current.CancellationToken);
        return (version, handler.Request);
    }

    private static HttpResponseMessage Release(string tag, bool draft = false, bool prerelease = false) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(
                $$"""{"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":{{(prerelease ? "true" : "false")}}}"""),
        };

    [Fact]
    public async Task APublishedStableRelease_IsTheLatestVersion_AskedForAsGitHubRequires()
    {
        var (version, request) = await AskAsync(_ => Release("v4.1.2"));

        Assert.Equal(new UpdateVersion(4, 1, 2), version);
        Assert.Equal("https://api.github.com/repos/cadwal/BookDB/releases/latest", request!.RequestUri!.ToString());
        Assert.Equal(BookDbUserAgent.Value, request.Headers.UserAgent.ToString());
    }

    [Theory]
    [InlineData("v4.2.0", true, false)]
    [InlineData("v4.2.0", false, true)]
    [InlineData("nightly", false, false)]
    public async Task ADraftAPrereleaseOrAnUnversionedTag_IsNoUpdate(string tag, bool draft, bool prerelease)
    {
        var (version, _) = await AskAsync(_ => Release(tag, draft, prerelease));

        Assert.Null(version);
    }

    [Fact]
    public async Task ARefusedRequest_IsNoUpdate()
    {
        var (version, _) = await AskAsync(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));

        Assert.Null(version);
    }

    [Fact]
    public async Task NoNetworkOrABadBody_IsNoUpdate()
    {
        var (offline, _) = await AskAsync(_ => throw new HttpRequestException("offline"));
        var (garbled, _) = await AskAsync(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>") });

        Assert.Null(offline);
        Assert.Null(garbled);
    }
}
