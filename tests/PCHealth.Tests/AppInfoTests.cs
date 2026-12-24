using PCHealth.Core;

namespace PCHealth.Tests;

public class AppInfoTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "nyanitor-test-" + Guid.NewGuid().ToString("N"));
    string Old => Path.Combine(_root, "PCHealth");
    string New => Path.Combine(_root, "Nyanitor");

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

    [Fact]
    public void Migrate_CopiesOldDataWhenNewFolderMissing()
    {
        Directory.CreateDirectory(Old);
        File.WriteAllText(Path.Combine(Old, "history.json"), "{\"crc\":5151}");

        AppInfo.Migrate(Old, New);

        Assert.Equal("{\"crc\":5151}", File.ReadAllText(Path.Combine(New, "history.json")));
        Assert.True(File.Exists(Path.Combine(Old, "history.json"))); // the old folder isn't deleted
    }

    [Fact]
    public void Migrate_NeverOverwritesExistingNewFolder()
    {
        Directory.CreateDirectory(Old);
        Directory.CreateDirectory(New);
        File.WriteAllText(Path.Combine(Old, "history.json"), "old");
        File.WriteAllText(Path.Combine(New, "history.json"), "new");

        AppInfo.Migrate(Old, New);

        Assert.Equal("new", File.ReadAllText(Path.Combine(New, "history.json")));
    }

    [Fact]
    public void Migrate_DoesNothingWithoutOldFolder()
    {
        AppInfo.Migrate(Old, New);

        Assert.False(Directory.Exists(New));
    }
}
