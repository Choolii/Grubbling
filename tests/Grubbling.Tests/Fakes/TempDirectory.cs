namespace Grubbling.Tests.Fakes;

// A folder unique to one test. It is deleted when the test ends, so runs leave nothing behind.
public sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Folder = Path.Combine(Path.GetTempPath(), "grubbling-tests", Guid.NewGuid().ToString("N"));
    }

    public string Folder { get; }

    public void Dispose()
    {
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }
    }
}
