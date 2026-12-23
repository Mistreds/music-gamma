namespace Gamma.Desktop.Services;

public static class DatabaseLocator
{
    public static string Resolve(string? baseDirectory = null) =>
        Path.Combine(DataDirectory(baseDirectory ?? AppContext.BaseDirectory), "gamma.db");

    public static string SeedSqlFile(string? baseDirectory = null) =>
        Path.Combine(DataDirectory(baseDirectory ?? AppContext.BaseDirectory), "seed.sql");

    private static string DataDirectory(string baseDirectory)
    {
        var directory = new DirectoryInfo(baseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Gamma.sln")))
            {
                var data = Path.Combine(directory.FullName, "Data");
                Directory.CreateDirectory(data);
                return data;
            }

            directory = directory.Parent;
        }

        return baseDirectory;
    }
}
