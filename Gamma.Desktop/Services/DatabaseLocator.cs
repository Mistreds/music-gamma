namespace Gamma.Desktop.Services;

public static class DatabaseLocator
{
    public static string Resolve()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Gamma.sln")))
            {
                var data = Path.Combine(directory.FullName, "Data");
                Directory.CreateDirectory(data);
                return Path.Combine(data, "gamma.db");
            }

            directory = directory.Parent;
        }

        return Path.Combine(AppContext.BaseDirectory, "gamma.db");
    }
}
