using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Charbagh.Infrastructure.Persistence.Context;

public sealed class CharbaghDbContextFactory
    : IDesignTimeDbContextFactory<CharbaghDbContext>
{
    public CharbaghDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? ReadConnectionStringFromApiSettings()
            ?? throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection was not found. Set ConnectionStrings__DefaultConnection or ensure Charbagh.Api/appsettings.json is available.");

        var optionsBuilder = new DbContextOptionsBuilder<CharbaghDbContext>();
        optionsBuilder.UseSqlServer(connectionString);

        return new CharbaghDbContext(optionsBuilder.Options);
    }

    private static string? ReadConnectionStringFromApiSettings()
    {
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddCandidates(Directory.GetCurrentDirectory(), candidates);
        AddCandidates(AppContext.BaseDirectory, candidates);

        foreach (var settingsPath in candidates)
        {
            if (!File.Exists(settingsPath))
                continue;

            using var document = JsonDocument.Parse(File.ReadAllText(settingsPath));
            if (document.RootElement.TryGetProperty("ConnectionStrings", out var section) &&
                section.TryGetProperty("DefaultConnection", out var value) &&
                value.ValueKind == JsonValueKind.String)
            {
                var connectionString = value.GetString();
                if (!string.IsNullOrWhiteSpace(connectionString))
                    return connectionString;
            }
        }

        return null;
    }

    private static void AddCandidates(string startPath, ISet<string> candidates)
    {
        var current = new DirectoryInfo(startPath);
        while (current is not null)
        {
            candidates.Add(Path.Combine(current.FullName, "Charbagh.Api", "appsettings.json"));
            candidates.Add(Path.Combine(current.FullName, "appsettings.json"));
            current = current.Parent;
        }
    }
}
