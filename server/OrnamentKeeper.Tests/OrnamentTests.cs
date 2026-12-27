using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrnamentKeeper.Api.Data;
using OrnamentKeeper.Api.Ornaments;

namespace OrnamentKeeper.Tests;

public class OrnamentTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private record SeriesItem(Guid Id, string Name, int OrnamentCount);

    /// <summary>Each test gets its own account, so tests never see each other's ornaments.</summary>
    private HttpClient _client = null!;

    public async Task InitializeAsync() => _client = await factory.CreateSignedInClientAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task<OrnamentResponse> Add(object ornament) =>
        await Read<OrnamentResponse>(await _client.PostAsJsonAsync("/api/ornaments", ornament));

    private async Task<Guid> AddSeries(string name, HttpClient? client = null) =>
        (await Read<SeriesItem>(
            await (client ?? _client).PostAsJsonAsync("/api/series", new { name })
        )).Id;

    private async Task<OrnamentPage> List(string query = "", HttpClient? client = null) =>
        (await (client ?? _client).GetFromJsonAsync<OrnamentPage>($"/api/ornaments{query}"))!;

    private async Task<string[]> Names(string query) =>
        [.. (await List(query)).Items.Select(ornament => ornament.Name)];

    private static async Task AssertProblem(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(
            [field],
            problem.GetProperty("errors").EnumerateObject().Select(error => error.Name)
        );
    }

    // Adding, editing, and deleting

    [Fact]
    public async Task An_ornament_only_needs_a_name()
    {
        var added = await Add(new { name = "  Home Is Where the Dog Is ", notes = "  " });

        Assert.Equal("Home Is Where the Dog Is", added.Name);
        Assert.Null(added.Series);
        Assert.Null(added.Year);
        Assert.Null(added.Notes);
        Assert.False(added.IsSpecialEdition);
        Assert.Equal(added, await _client.GetFromJsonAsync<OrnamentResponse>($"/api/ornaments/{added.Id}"));
    }

    [Fact]
    public async Task Every_field_is_saved()
    {
        var seriesId = await AddSeries("Frosty Friends");

        var response = await _client.PostAsJsonAsync(
            "/api/ornaments",
            new
            {
                name = "Frosty Friends 2026",
                year = 2026,
                seriesId,
                numberInSeries = 47,
                isSpecialEdition = true,
                editionName = "Repaint",
                itemNumber = "5QXR8002",
                notes = "From Grandma",
            }
        );

        var added = await Read<OrnamentResponse>(response);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"/api/ornaments/{added.Id}", response.Headers.Location!.ToString());
        Assert.Equal(new SeriesSummary(seriesId, "Frosty Friends"), added.Series);
        Assert.Equal(2026, added.Year);
        Assert.Equal(47, added.NumberInSeries);
        Assert.True(added.IsSpecialEdition);
        Assert.Equal("Repaint", added.EditionName);
        Assert.Equal("5QXR8002", added.ItemNumber);
        Assert.Equal("From Grandma", added.Notes);
    }

    [Fact]
    public async Task Editing_replaces_every_field()
    {
        var seriesId = await AddSeries("Frosty Friends");
        var added = await Add(new { name = "Frosty", year = 2025, seriesId, numberInSeries = 46 });

        var edited = await Read<OrnamentResponse>(
            await _client.PutAsJsonAsync($"/api/ornaments/{added.Id}", new { name = "One-off" })
        );

        Assert.Equal(added.Id, edited.Id);
        Assert.Equal("One-off", edited.Name);
        Assert.Null(edited.Series);
        Assert.Null(edited.Year);
        Assert.Null(edited.NumberInSeries);
        Assert.Equal(added.AddedAt, edited.AddedAt);
        Assert.True(edited.UpdatedAt > added.UpdatedAt);
    }

    [Fact]
    public async Task A_rejected_edit_changes_nothing()
    {
        var added = await Add(new { name = "Frosty" });

        await AssertProblem(
            await _client.PutAsJsonAsync($"/api/ornaments/{added.Id}", new { name = " " }),
            "name"
        );

        Assert.Equal(added, Assert.Single((await List()).Items));
    }

    [Fact]
    public async Task Deleting_removes_only_that_ornament()
    {
        var gone = await Add(new { name = "Gone" });
        await Add(new { name = "Kept" });

        var first = await _client.DeleteAsync($"/api/ornaments/{gone.Id}");
        var second = await _client.DeleteAsync($"/api/ornaments/{gone.Id}");

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, second.StatusCode);
        Assert.Equal(["Kept"], await Names(""));
    }

    // Field rules

    [Fact]
    public async Task Field_rules_are_enforced()
    {
        var seriesId = await AddSeries("Frosty Friends");
        (object Ornament, string Field)[] cases =
        [
            (new { }, "name"),
            (new { name = " \0 " }, "name"),
            (new { name = new string('a', 201) }, "name"),
            (new { name = "A", year = 26 }, "year"),
            (new { name = "A", year = 20266 }, "year"),
            (new { name = "A", seriesId, numberInSeries = 0 }, "numberInSeries"),
            (new { name = "A", numberInSeries = 3 }, "numberInSeries"),
            (new { name = "A", isSpecialEdition = true }, "isSpecialEdition"),
            (new { name = "A", seriesId, editionName = "Repaint" }, "editionName"),
            (new { name = "A", seriesId = Guid.NewGuid() }, "seriesId"),
            (new { name = "A", itemNumber = new string('1', 51) }, "itemNumber"),
            (new { name = "A", notes = new string('n', 4001) }, "notes"),
            (new { name = "A", owner = new string('o', 101) }, "owner"),
            (new { name = "A", price = -1 }, "price"),
            (new { name = "A", price = 1000000 }, "price"),
            (new { name = "A", price = 1.234 }, "price"),
        ];

        foreach (var (ornament, field) in cases)
        {
            await AssertProblem(await _client.PostAsJsonAsync("/api/ornaments", ornament), field);
        }
        Assert.Equal(0, (await List()).Total);
    }

    [Fact]
    public async Task Special_editions_can_share_a_series_year_and_number()
    {
        var seriesId = await AddSeries("Frosty Friends");
        await Add(new { name = "Standard", year = 2026, seriesId, numberInSeries = 47 });
        await Add(new { name = "Repaint", year = 2026, seriesId, numberInSeries = 47, isSpecialEdition = true, editionName = "Repaint" });
        await Add(new { name = "Unnumbered", year = 2026, seriesId, isSpecialEdition = true });

        Assert.Equal(3, (await List($"?seriesId={seriesId}&year=2026")).Total);
    }

    // Series

    [Fact]
    public async Task Series_are_listed_by_name_with_their_ornament_counts()
    {
        var toymaker = await AddSeries("Toymaker Santa");
        await AddSeries("Frosty Friends");
        await Add(new { name = "Santa", seriesId = toymaker });

        var series = await _client.GetFromJsonAsync<SeriesItem[]>("/api/series");

        Assert.Equal(
            [("Frosty Friends", 0), ("Toymaker Santa", 1)],
            series!.Select(item => (item.Name, item.OrnamentCount))
        );
    }

    [Fact]
    public async Task Adding_an_existing_series_returns_it()
    {
        var original = await AddSeries("Frosty Friends");

        Assert.Equal(original, await AddSeries(" FROSTY friends "));
        Assert.Single((await _client.GetFromJsonAsync<SeriesItem[]>("/api/series"))!);
    }

    [Fact]
    public async Task Adding_the_same_series_at_once_creates_one()
    {
        var ids = await Task.WhenAll(
            Enumerable.Range(0, 8).Select(_ => AddSeries("Frosty Friends"))
        );

        Assert.Single(ids.Distinct());
    }

    [Theory]
    [InlineData(" ")]
    [InlineData(null)]
    public async Task A_series_needs_a_name(string? name)
    {
        await AssertProblem(await _client.PostAsJsonAsync("/api/series", new { name }), "name");
    }

    // Search, filters, sorting, and paging

    private async Task<Guid> AddSamples()
    {
        var frosty = await AddSeries("Frosty Friends");
        await Add(new { name = "Snow Tube", year = 2026, seriesId = frosty, numberInSeries = 47, itemNumber = "5QXR8002" });
        await Add(new { name = "Igloo", year = 2025, seriesId = frosty, isSpecialEdition = true });
        await Add(new { name = "Dog Doormat", year = 2025, itemNumber = "1HGO3590" });
        await Add(new { name = "100% Wool_Mitten" });
        return frosty;
    }

    [Theory]
    [InlineData("snow", "Snow Tube")]
    [InlineData("FROSTY", "Igloo,Snow Tube")]
    [InlineData("tube frosty", "Snow Tube")]
    [InlineData("hgo35", "Dog Doormat")]
    [InlineData("frosty doormat", "")]
    [InlineData("%", "100% Wool_Mitten")]
    [InlineData("_", "100% Wool_Mitten")]
    [InlineData("\\", "")]
    [InlineData("   ", "100% Wool_Mitten,Dog Doormat,Igloo,Snow Tube")]
    public async Task Search_covers_name_series_and_item_number(string search, string expected)
    {
        await AddSamples();

        var names = await Names($"?search={Uri.EscapeDataString(search)}");

        Assert.Equal(expected, string.Join(",", names));
    }

    [Fact]
    public async Task Filters_work_alone_and_together()
    {
        var frosty = await AddSamples();

        Assert.Equal(["Dog Doormat", "Igloo"], await Names("?year=2025"));
        Assert.Equal(["Igloo", "Snow Tube"], await Names($"?seriesId={frosty}"));
        Assert.Equal(["100% Wool_Mitten", "Dog Doormat"], await Names("?oneOffsOnly=true"));
        Assert.Equal(["Igloo"], await Names("?specialEditionsOnly=true"));
        Assert.Equal(["Dog Doormat"], await Names("?year=2025&oneOffsOnly=true"));
        Assert.Equal(["Snow Tube"], await Names($"?year=2026&seriesId={frosty}&search=tube"));
    }

    [Theory]
    [InlineData("name", "100% Wool_Mitten,Dog Doormat,Igloo,Snow Tube")]
    [InlineData("yearNewest", "Snow Tube,Dog Doormat,Igloo,100% Wool_Mitten")]
    [InlineData("yearOldest", "Dog Doormat,Igloo,Snow Tube,100% Wool_Mitten")]
    [InlineData("recentlyAdded", "100% Wool_Mitten,Dog Doormat,Igloo,Snow Tube")]
    public async Task Sorting_puts_ornaments_without_a_year_last(string sort, string expected)
    {
        await AddSamples();

        Assert.Equal(expected, string.Join(",", await Names($"?sort={sort}")));
    }

    [Fact]
    public async Task Paging_covers_everything_once_and_keeps_the_total()
    {
        // The same name and year, so only the tie-breaker keeps the order steady.
        for (var i = 0; i < 5; i++)
        {
            await Add(new { name = "Twin", year = 2026 });
        }

        var pages = new[]
        {
            await List("?page=1&pageSize=2"),
            await List("?page=2&pageSize=2"),
            await List("?page=3&pageSize=2"),
        };

        Assert.Equal([2, 2, 1], pages.Select(page => page.Items.Count));
        Assert.All(pages, page => Assert.Equal(5, page.Total));
        Assert.Equal(5, pages.SelectMany(page => page.Items).DistinctBy(item => item.Id).Count());
        Assert.Empty((await List("?page=4&pageSize=2")).Items);
    }

    [Theory]
    [InlineData("?page=0", "page")]
    [InlineData("?page=2147483647", "page")]
    [InlineData("?pageSize=101", "pageSize")]
    [InlineData("?sort=color", "sort")]
    public async Task Unusable_list_options_are_rejected(string query, string field)
    {
        await AssertProblem(await _client.GetAsync($"/api/ornaments{query}"), field);
    }

    [Fact]
    public async Task Years_are_listed_once_newest_first()
    {
        await AddSamples();

        var years = await _client.GetFromJsonAsync<List<int>>("/api/ornaments/years");

        Assert.Equal([2026, 2025], years!);
    }

    [Fact]
    public async Task Owners_are_listed_once_in_name_order()
    {
        await Add(new { name = "Tree Topper", owner = "Tyler" });
        await Add(new { name = "Bell", owner = "Sam" });
        await Add(new { name = "Star", owner = "Tyler" });
        await Add(new { name = "Plain" });

        var owners = await _client.GetFromJsonAsync<List<string>>("/api/ornaments/owners");

        Assert.Equal(["Sam", "Tyler"], owners!);
    }

    [Fact]
    public async Task Owners_differing_only_in_capitals_are_saved_as_one()
    {
        await Add(new { name = "Tree Topper", owner = "Tyler" });
        var star = await Add(new { name = "Star", owner = "tyler" });

        Assert.Equal("Tyler", star.Owner);
        Assert.Equal(["Tyler"], (await _client.GetFromJsonAsync<List<string>>("/api/ornaments/owners"))!);
    }

    [Fact]
    public async Task Price_is_saved_in_dollars()
    {
        var added = await Add(new { name = "Bell", price = 12.5 });

        Assert.Equal(12.5m, added.Price);
    }

    // Keeping accounts apart

    [Fact]
    public async Task Another_account_cannot_see_or_change_anything()
    {
        var seriesId = await AddSeries("Frosty Friends");
        var mine = await Add(new { name = "Mine", year = 2026, seriesId });
        var other = await factory.CreateSignedInClientAsync();
        var url = $"/api/ornaments/{mine.Id}";

        Assert.Equal(0, (await List("", other)).Total);
        Assert.Equal(0, (await List($"?seriesId={seriesId}", other)).Total);
        Assert.Empty((await other.GetFromJsonAsync<int[]>("/api/ornaments/years"))!);
        Assert.Empty((await other.GetFromJsonAsync<SeriesItem[]>("/api/series"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync(url, new { name = "Taken" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync(url)).StatusCode);

        Assert.Equal(mine, await _client.GetFromJsonAsync<OrnamentResponse>(url));
    }

    [Fact]
    public async Task Another_accounts_series_cannot_be_used()
    {
        var seriesId = await AddSeries("Frosty Friends");
        var other = await factory.CreateSignedInClientAsync();
        var theirs = await Read<OrnamentResponse>(
            await other.PostAsJsonAsync("/api/ornaments", new { name = "Theirs" })
        );

        await AssertProblem(
            await other.PostAsJsonAsync("/api/ornaments", new { name = "New", seriesId }),
            "seriesId"
        );
        await AssertProblem(
            await other.PutAsJsonAsync($"/api/ornaments/{theirs.Id}", new { name = "Edited", seriesId }),
            "seriesId"
        );
        Assert.NotEqual(seriesId, await AddSeries("Frosty Friends", other));
    }

    [Fact]
    public async Task The_database_refuses_a_series_from_another_collection()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var mine = new Collection();
        var theirs = new Collection();
        var series = new Series { CollectionId = theirs.Id, Name = "A", NormalizedName = "A" };
        db.AddRange(mine, theirs, series);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        db.Add(new Ornament { CollectionId = mine.Id, Name = "Mixed up", SeriesId = series.Id });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Signed_out_requests_are_rejected()
    {
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/ornaments")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/series")).StatusCode);
    }

    [Fact]
    public async Task Adding_again_with_the_same_id_does_not_add_a_second_one()
    {
        var client = await factory.CreateSignedInClientAsync();
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Send("Santa", client)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send("Santa, fixed", client)).StatusCode);

        var page = await client.GetFromJsonAsync<OrnamentPage>("/api/ornaments");
        Assert.Equal((id, "Santa, fixed"), (page!.Items.Single().Id, page.Items.Single().Name));

        // Someone else's ornament cannot be reached this way.
        var stranger = await factory.CreateSignedInClientAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await Send("Mine now", stranger)).StatusCode);
        Assert.Equal("Santa, fixed", (await client.GetFromJsonAsync<OrnamentResponse>($"/api/ornaments/{id}"))!.Name);

        Task<HttpResponseMessage> Send(string name, HttpClient sender) =>
            sender.PostAsJsonAsync("/api/ornaments", new { id, name });
    }
}
