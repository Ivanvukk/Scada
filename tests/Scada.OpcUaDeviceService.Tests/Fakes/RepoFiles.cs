namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Reads shipped files (project, configuration, deployment) from the repository the tests were built from.
/// </summary>
internal static class RepoFiles
{
    private static readonly Lazy<string> Root = new(() =>
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "src", "Scada.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root with src/Scada.sln not found.");
    });

    public static string Read(string relativePath) => File.ReadAllText(Path.Combine(Root.Value, relativePath));
}
