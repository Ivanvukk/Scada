namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// New, empty temporary folder that is deleted on dispose.
/// </summary>
internal sealed class TempDirectory : IDisposable
{
    /// <summary>Creates the folder.</summary>
    public TempDirectory()
    {
        Path = Directory.CreateTempSubdirectory("scada-it-").FullName;
    }

    /// <summary>Absolute path of the folder.</summary>
    public string Path { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // A file still open by a disposed SDK object must not fail the test.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
