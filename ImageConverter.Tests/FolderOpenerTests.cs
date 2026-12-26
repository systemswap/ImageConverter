using ImageConverter.Core.Platform;
using ImageConverter.Services;

namespace ImageConverter.Tests;

/// <summary>Showing exported files in the file manager: URIs, grouping and the D-Bus call.</summary>
public class FolderOpenerTests
{
    [Fact]
    public void FileUri_EncodesEverythingOutsideTheUnreservedCharacters()
    {
        Assert.Equal("file:///tmp/a-b_c.d~e.png", FolderOpener.ToFileUri("/tmp/a-b_c.d~e.png"));
        Assert.Equal("file:///tmp/Bild%20%281%29.png", FolderOpener.ToFileUri("/tmp/Bild (1).png"));
        Assert.Equal("file:///tmp/%C3%A4%C3%B6%C3%BC%C3%9F.jpg", FolderOpener.ToFileUri("/tmp/äöüß.jpg"));
        // a comma would split the dbus-send array, "%" and "#" would be read as an escape or a fragment
        Assert.Equal("file:///tmp/a%2Cb%25c%23d%27e.png", FolderOpener.ToFileUri("/tmp/a,b%c#d'e.png"));
    }

    [Fact]
    public void GroupByFolder_KeepsTheOrderAndDropsDuplicates()
    {
        var groups = FolderOpener.GroupByFolder(["/x/b/2.png", "/x/a/1.png", "/x/b/3.png", "/x/b/2.png", ""]);

        Assert.Equal(["/x/b", "/x/a"], groups.Select(g => g.Folder));
        Assert.Equal(["/x/b/2.png", "/x/b/3.png"], groups[0].Files);
        Assert.Equal(["/x/a/1.png"], groups[1].Files);
    }

    [Fact]
    public void GroupByFolder_OpensAtMostAFewFolders()
    {
        var files = Enumerable.Range(0, 20).Select(i => $"/x/{i}/bild.png").ToList();

        Assert.Equal(FolderOpener.MaxFolders, FolderOpener.GroupByFolder(files).Count);
    }

    [Fact]
    public void DbusCall_PassesAllFilesAsOneArrayAndWaitsForTheReply()
    {
        var args = FolderOpener.DbusSendArgs(["file:///x/a%2C1.png", "file:///x/b.png"]);

        Assert.Contains("--print-reply", args);   // waits, so that a missing service falls back to opening the folder
        Assert.Contains("org.freedesktop.FileManager1.ShowItems", args);
        Assert.Equal("array:string:file:///x/a%2C1.png,file:///x/b.png", args[^2]);
        Assert.Equal("string:", args[^1]);   // startup id: empty

        var gdbus = FolderOpener.GdbusArgs(["file:///x/a.png", "file:///x/b.png"]);
        Assert.Equal("['file:///x/a.png','file:///x/b.png']", gdbus[^2]);
    }

    [Fact]
    public void OpenFolderAfterExport_IsOnByDefaultAndSurvivesSaving()
    {
        Assert.True(new AppSettings().OpenFolderAfterExport);

        var file = Path.Combine(Path.GetTempPath(), $"ic-settings-{Guid.NewGuid():N}.json");
        try
        {
            new AppSettings(OpenFolderAfterExport: false).Save(file);
            Assert.False(AppSettings.Load(file).OpenFolderAfterExport);
            File.WriteAllText(file, "{ \"Language\": \"en\" }");   // older file without the entry
            Assert.True(AppSettings.Load(file).OpenFolderAfterExport);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
