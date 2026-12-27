using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrnamentKeeper.Api.Accounts;
using OrnamentKeeper.Api.Data;
using OrnamentKeeper.Api.Ornaments;

namespace OrnamentKeeper.Tests;

public class ImportTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string List = """"
        Name,Year,Series,Number in series,Special edition,Edition name,Item number,Notes
        Frosty Friends 2026,2026,Frosty Friends,47,,,5QXR8002,
        "Frosty, again",2026,FROSTY FRIENDS,47,yes,Repaint,,"She wrote ""blue one"""
        Mom’s café,,,,no,,,"Line one
        line two"
        """";

    private async Task<string> CreateAccount()
    {
        var username = $"{Guid.NewGuid():N}"[..20];
        await using var scope = factory.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
        Assert.True((await accounts.CreateAsync(username, "correct horse battery")).Succeeded);
        return username;
    }

    private async Task<(int Code, string Output)> Import(string csv, params string[] args)
    {
        var output = new StringWriter();
        var code = await ImportCommand.RunAsync(
            ["import-ornaments", .. args],
            factory.Services,
            new StringReader(csv),
            output
        );
        return (code, output.ToString());
    }

    private async Task<List<Ornament>> Saved(string username)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = await db.Users.Where(u => u.UserName == username).Select(u => u.CollectionId).SingleAsync();
        return await db
            .Ornaments.Include(o => o.Series)
            .Where(o => o.CollectionId == id)
            .OrderBy(o => o.AddedAt)
            .ToListAsync();
    }

    [Fact]
    public async Task Saves_every_field_and_reuses_series()
    {
        var username = await CreateAccount();
        var (code, output) = await Import(List, username, "--save");
        Assert.True(code == 0, output);

        var saved = await Saved(username);
        Assert.Equal(["Frosty Friends 2026", "Frosty, again", "Mom’s café"], saved.Select(o => o.Name));
        Assert.Equal((2026, 47, "5QXR8002"), (saved[0].Year, saved[0].NumberInSeries, saved[0].ItemNumber));
        Assert.Equal("Frosty Friends", saved[0].Series!.Name);
        Assert.Equal(saved[0].SeriesId, saved[1].SeriesId);
        Assert.True(saved[1].IsSpecialEdition);
        Assert.Equal(("Repaint", "She wrote \"blue one\""), (saved[1].EditionName, saved[1].Notes));
        Assert.Null(saved[2].Series);
        Assert.Equal("Line one\nline two", saved[2].Notes!.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task Only_checks_unless_told_to_save()
    {
        var username = await CreateAccount();
        var (code, output) = await Import(List, username);
        Assert.Equal(0, code);
        Assert.Contains("Frosty Friends: 2", output);
        Assert.Contains("only a check", output);
        Assert.Empty(await Saved(username));
    }

    [Fact]
    public async Task Cannot_be_loaded_twice()
    {
        var username = await CreateAccount();
        await Import(List, username, "--save");
        var (code, output) = await Import(List, username, "--save");
        Assert.Equal(1, code);
        Assert.Contains("already has 3 ornaments", output);
        Assert.Equal(3, (await Saved(username)).Count);
    }

    [Theory]
    [InlineData("name,year\nGood,1999\nBad,'99", "Line 3: The year ''99' is not a whole number.")]
    [InlineData("name,year\nGood,1999\n,2001", "Line 3: Enter a name.")]
    [InlineData("name,number in series\nBad,4", "Line 2: Choose a series before adding a number.")]
    [InlineData("name,series,special edition\nBad,Frosty,maybe", "Line 2: The special edition must be yes or no.")]
    [InlineData("name,year\nHome, sweet home,1999", "Line 2: Has 3 columns instead of 2.")]
    [InlineData("name,color\nBad,red", "The first line must name the columns.")]
    [InlineData("", "The first line must name the columns.")]
    [InlineData("name,\"year\nBad,1999", "Line 1: The quotation marks do not match up.")]
    public async Task One_problem_saves_nothing(string csv, string problem)
    {
        var username = await CreateAccount();
        var (code, output) = await Import(csv, username, "--save");
        Assert.Equal(1, code);
        Assert.Contains(problem, output);
        Assert.Empty(await Saved(username));
    }

    [Fact]
    public async Task Needs_an_existing_account()
    {
        var (code, output) = await Import(List, "nobody", "--save");
        Assert.Equal(1, code);
        Assert.Contains("No account uses", output);
    }
}
