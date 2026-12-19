using System.Net.Http;
using System.Reflection;
using System.Text.RegularExpressions;
using BookDB.MetadataSources.Registration;
using BookDB.MetadataSources.Sources;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BookDB.Logic.Tests.MetadataSources;

public class BookDbUserAgentTests
{
    private static readonly string RunningVersion =
        typeof(BookDbUserAgent).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
            .InformationalVersion.Split('+')[0];

    [Fact]
    public void Value_NamesProductRunningVersionAndHome_WithoutAnEmailAddress()
    {
        Assert.Equal($"BookDB/{RunningVersion} (+https://github.com/cadwal/BookDB)", BookDbUserAgent.Value);
        Assert.DoesNotContain("@", BookDbUserAgent.Value);
        Assert.NotEqual("BookDB/1.0", BookDbUserAgent.Value.Split(' ')[0]);
        Assert.Matches(new Regex(@"^BookDB/\d+\.\d+\.\d+\S* \(\+https://github\.com/cadwal/BookDB\)$"), BookDbUserAgent.Value);
    }

    [Theory]
    [InlineData(nameof(GoogleBooksClient))]
    [InlineData(nameof(OpenLibraryClient))]
    [InlineData(nameof(LibrisKbClient))]
    [InlineData(nameof(IsbnSearchOrgClient))]
    public void EveryMetadataSource_SendsTheSharedUserAgent(string clientName)
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddMetadataSources()
            .BuildServiceProvider();

        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(clientName);

        Assert.Equal(BookDbUserAgent.Value, client.DefaultRequestHeaders.UserAgent.ToString());
        Assert.Single(client.DefaultRequestHeaders.UserAgent, p => p.Product?.Name == "BookDB");
    }
}
