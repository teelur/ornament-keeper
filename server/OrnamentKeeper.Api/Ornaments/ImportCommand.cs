using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Api.Ornaments;

/// <summary>
/// Loads a list into an empty collection, for moving someone over from their notes. Reads CSV, and
/// only checks it unless told to save. If any line has a problem, nothing is saved.
/// </summary>
public static class ImportCommand
{
    private const string Name = "import-ornaments";
    private const string Save = "--save";

    private static readonly string[] Columns =
    [
        "name",
        "year",
        "series",
        "number in series",
        "special edition",
        "edition name",
        "item number",
        "notes",
    ];

    public static bool IsCommand(string[] args) => args is [Name, ..];

    /// <returns>The process exit code.</returns>
    public static async Task<int> RunAsync(
        string[] args,
        IServiceProvider services,
        TextReader csv,
        TextWriter output
    )
    {
        if (args is not ([Name, _] or [Name, _, Save]))
        {
            await output.WriteLineAsync($"Usage: {Name} <username> [{Save}] < list.csv");
            return 1;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var normalizedName = args[1].ToUpperInvariant();
        var collectionId = await db
            .Users.Where(user => user.NormalizedUserName == normalizedName)
            .Select(user => (Guid?)user.CollectionId)
            .SingleOrDefaultAsync();
        if (collectionId is null)
        {
            await output.WriteLineAsync($"No account uses '{args[1]}'.");
            return 1;
        }

        var existing = await db.Ornaments.CountAsync(o => o.CollectionId == collectionId);
        if (existing > 0)
        {
            // Otherwise running this twice would add everything twice.
            await output.WriteLineAsync(
                $"This collection already has {existing} ornaments. Importing needs an empty one."
            );
            return 1;
        }

        var series = await db
            .Series.Where(s => s.CollectionId == collectionId)
            .ToDictionaryAsync(s => s.NormalizedName);
        var (ornaments, problems) = Read(csv, collectionId.Value, series);

        foreach (var problem in problems)
        {
            await output.WriteLineAsync(problem);
        }
        if (problems.Count > 0 || ornaments.Count == 0)
        {
            await output.WriteLineAsync(
                $"Nothing was saved. Problems: {problems.Count}. Good lines: {ornaments.Count}."
            );
            return 1;
        }

        await output.WriteLineAsync(
            $"""
            Ornaments:         {ornaments.Count}
            In a series:       {ornaments.Count(o => o.Series is not null)}
            One-offs:          {ornaments.Count(o => o.Series is null)}
            Special editions:  {ornaments.Count(o => o.IsSpecialEdition)}
            Without a year:    {ornaments.Count(o => o.Year is null)}
            """
        );
        foreach (var group in ornaments.Where(o => o.Series is not null).GroupBy(o => o.Series!.Name))
        {
            await output.WriteLineAsync($"  {group.Key}: {group.Count()}");
        }

        if (args is not [.., Save])
        {
            await output.WriteLineAsync($"This was only a check. Add {Save} to save these.");
            return 0;
        }

        db.Ornaments.AddRange(ornaments);
        await db.SaveChangesAsync(); // One transaction, so it saves everything or nothing.
        await output.WriteLineAsync($"Saved {ornaments.Count} ornaments.");
        return 0;
    }

    private static (List<Ornament>, List<string> Problems) Read(
        TextReader csv,
        Guid collectionId,
        Dictionary<string, Series> series
    )
    {
        var ornaments = new List<Ornament>();
        var problems = new List<string>();
        using var parser = new TextFieldParser(csv) { HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(",");

        string[] firstLine;
        try
        {
            firstLine = parser.ReadFields() ?? [];
        }
        catch (MalformedLineException)
        {
            problems.Add("Line 1: The quotation marks do not match up.");
            return (ornaments, problems);
        }

        // Spreadsheet apps may start the file with an invisible mark.
        var header = firstLine
            .Select(column => column.Trim('\uFEFF', ' ').ToLowerInvariant())
            .ToList();
        var unknown = header.Except(Columns).ToList();
        if (!header.Contains("name") || unknown.Count > 0 || header.Distinct().Count() < header.Count)
        {
            problems.Add($"The first line must name the columns. Use: {string.Join(", ", Columns)}.");
            return (ornaments, problems);
        }

        // Keeps the order of the list when sorting by recently added.
        var addedAt = DateTimeOffset.UtcNow;

        while (!parser.EndOfData)
        {
            var line = parser.LineNumber;
            string[] fields;
            try
            {
                fields = parser.ReadFields()!;
            }
            catch (MalformedLineException)
            {
                problems.Add($"Line {line}: The quotation marks do not match up.");
                continue;
            }
            if (fields.Length != header.Count)
            {
                problems.Add($"Line {line}: Has {fields.Length} columns instead of {header.Count}.");
                continue;
            }

            var errors = new List<string>();
            var seriesName = Text("series");
            if (seriesName?.Length > Series.NameMaxLength)
            {
                errors.Add($"The series name is over {Series.NameMaxLength} characters.");
            }

            var input = new OrnamentInput(
                Text("name"),
                Number("year"),
                // The rules only look at whether there is a series.
                seriesName is null ? null : Guid.Empty,
                Number("number in series"),
                YesOrNo("special edition"),
                Text("edition name"),
                Text("item number"),
                Text("notes")
            ).Clean();
            errors.AddRange(input.Validate().SelectMany(error => error.Value));
            if (errors.Count > 0)
            {
                problems.Add($"Line {line}: {string.Join(" ", errors)}");
                continue;
            }

            addedAt = addedAt.AddMilliseconds(1);
            var ornament = new Ornament
            {
                CollectionId = collectionId,
                Name = input.Name!,
                AddedAt = addedAt,
            };
            input.CopyTo(ornament);
            ornament.SeriesId = null;
            ornament.Series = seriesName is null ? null : FindOrAdd(seriesName);
            ornaments.Add(ornament);

            string? Text(string column)
            {
                var index = header.IndexOf(column);
                return index < 0 ? null : OrnamentInput.Clean(fields[index]);
            }

            int? Number(string column)
            {
                var text = Text(column);
                if (text is null)
                {
                    return null;
                }
                if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                {
                    return number;
                }
                errors.Add($"The {column} '{text}' is not a whole number.");
                return null;
            }

            bool YesOrNo(string column)
            {
                switch (Text(column)?.ToLowerInvariant())
                {
                    case null or "no":
                        return false;
                    case "yes":
                        return true;
                    default:
                        errors.Add($"The {column} must be yes or no.");
                        return false;
                }
            }
        }
        return (ornaments, problems);

        Series FindOrAdd(string name)
        {
            var key = Series.Normalize(name);
            if (!series.TryGetValue(key, out var found))
            {
                found = new Series { CollectionId = collectionId, Name = name, NormalizedName = key };
                series.Add(key, found);
            }
            return found;
        }
    }

    /// <summary>Standard input as UTF-8, whatever the machine's language settings are.</summary>
    public static TextReader OpenInput() => new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
}
