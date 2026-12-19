using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BookDB.MetadataSources.Sources;
using Xunit;

namespace BookDB.Logic.Tests.MetadataSources;

// Libris Xsearch Dublin Core JSON (confirmed via live API spike on 2026-03-24)
public class LibrisKbClientTests
{
    private const string ValidLibrisXsearchJson = @"{
  ""xsearch"": {
    ""from"": 1,
    ""to"": 1,
    ""records"": 1,
    ""list"": [
      {
        ""identifier"": ""http://libris.kb.se/bib/14744529"",
        ""title"": ""Anteckningar fran en kolchos"",
        ""creator"": ""Rausing, Sigrid, 1962-"",
        ""isbn"": ""9789100137403"",
        ""type"": ""book"",
        ""publisher"": ""Stockholm : Bonnier"",
        ""date"": ""2014"",
        ""language"": ""swe""
      }
    ]
  }
}";

    private static LibrisKbClient CreateClient(string responseJson)
    {
        var handler = new MockHttpMessageHandler(responseJson, HttpStatusCode.OK);
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new System.Uri("https://libris.kb.se/")
        };
        return new LibrisKbClient(httpClient);
    }

    [Fact]
    public async Task FetchAsync_ValidIsbn_ReturnsBookMetadataWithTitleAndAuthors()
    {
        var client = CreateClient(ValidLibrisXsearchJson);
        var result = await client.FetchAsync("9789100137403", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("Anteckningar fran en kolchos", result.Title);
        // Creator "Rausing, Sigrid, 1962-" is stripped of dates AND flipped from sort order to display order.
        Assert.Equal("Sigrid Rausing", Assert.Single(result.Authors));
    }

    [Theory]
    // Sort order flips to display order; the birth date is stripped first.
    [InlineData("Connelly, Michael, 1962-", "Michael Connelly")]
    [InlineData("Rausing, Sigrid, 1962-", "Sigrid Rausing")]
    // A creator already in display order (no comma) is left as-is.
    [InlineData("Astrid Lindgren", "Astrid Lindgren")]
    // A corporate creator with no comma passes through unchanged.
    [InlineData("Sveriges riksdag", "Sveriges riksdag")]
    public async Task FetchAsync_NormalizesCreatorToDisplayOrder(string creator, string expectedAuthor)
    {
        var json = ValidLibrisXsearchJson.Replace("Rausing, Sigrid, 1962-", creator);
        var client = CreateClient(json);

        var result = await client.FetchAsync("9789100137403", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(expectedAuthor, Assert.Single(result.Authors));
    }

    // LIBRIS's answer for 9789180580465 as recorded on 2026-11-14: publisher and date arrive as arrays.
    private const string ListValuedLibrisXsearchJson = @"{""xsearch"":{""from"":1,""to"":1,""records"":1,""list"":[{""identifier"":""http://libris.kb.se/bib/cxqt33jd95hmr0np"",""title"":""Svärdfiskens hemlighet"",""creator"":""Jacobs, Edgar P."",""isbn"":""9789180580465"",""type"":""book"",""publisher"":[""Trosa : Cobolt"",""""],""date"":[""[2025]"",""2025"",""2025""],""language"":""swe""}]}}";

    [Fact]
    public async Task FetchAsync_FieldsArrivingAsArrays_GiveTheBookFromTheirFirstValue()
    {
        var client = CreateClient(ListValuedLibrisXsearchJson);

        var result = await client.FetchAsync("9789180580465", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("Svärdfiskens hemlighet", result.Title);
        Assert.Equal("Edgar P. Jacobs", Assert.Single(result.Authors));
        Assert.Equal("Cobolt", result.Publisher);
        Assert.Equal("[2025]", result.PubDate);
        Assert.Equal("sv", result.Language);
    }

    [Theory]
    [InlineData(@"[""Svärdfiskens hemlighet""]")]
    [InlineData(@"["""", ""Svärdfiskens hemlighet""]")]
    [InlineData(@"[{""note"": ""x""}, ""Svärdfiskens hemlighet""]")]
    public async Task FetchAsync_TitleAsArray_TakesItsFirstNonEmptyString(string titleJson)
    {
        var json = ListValuedLibrisXsearchJson.Replace(@"""Svärdfiskens hemlighet""", titleJson);
        var client = CreateClient(json);

        var result = await client.FetchAsync("9789180580465", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("Svärdfiskens hemlighet", result.Title);
    }

    [Theory]
    [InlineData(@"[""Jacobs, Edgar P., 1904-1987"", ""Sente, Yves""]", new[] { "Edgar P. Jacobs", "Yves Sente" })]
    [InlineData(@"["""", ""Sente, Yves"", {""note"": ""x""}, ""Sente, Yves, 1964-""]", new[] { "Yves Sente" })]
    [InlineData(@"{""name"": ""Sente, Yves""}", new string[0])]
    public async Task FetchAsync_SeveralCreators_AreAllAuthors(string creatorJson, string[] expectedAuthors)
    {
        var json = ListValuedLibrisXsearchJson.Replace(@"""Jacobs, Edgar P.""", creatorJson);
        var client = CreateClient(json);

        var result = await client.FetchAsync("9789180580465", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(expectedAuthors, result.Authors);
    }

    [Fact]
    public async Task FetchAsync_FieldOfAnotherShape_IsAbsentAndTheRestComesThrough()
    {
        var json = ListValuedLibrisXsearchJson.Replace(@"[""[2025]"",""2025"",""2025""]", @"{""year"": 2025}");
        var client = CreateClient(json);

        var result = await client.FetchAsync("9789180580465", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Null(result.PubDate);
        Assert.Equal("Svärdfiskens hemlighet", result.Title);
        Assert.Equal("Cobolt", result.Publisher);
    }

    [Fact]
    public async Task FetchAsync_EmptyItems_ReturnsNull()
    {
        var emptyJson = @"{""xsearch"": {""from"": 1, ""to"": 0, ""records"": 0, ""list"": []}}";
        var client = CreateClient(emptyJson);
        var result = await client.FetchAsync("9789100137403", CancellationToken.None);
        Assert.Null(result);
    }
}
