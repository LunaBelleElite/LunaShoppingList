using System.Runtime.CompilerServices;
using LunaPluginsLibrary.Sync;

namespace LunaShoppingList.Core.Tests.Sync;

/// <summary>The copied library files are untouched, and no newer release sits in the public library checkout beside the repo.</summary>
public class SharedCopyTests
{
    private static string RepoRoot([CallerFilePath] string here = "") => SharedCopyCheck.FindRepoRoot(Path.GetDirectoryName(here)!)!;

    [Fact]
    public void BothSharedFolders_AreUntouched_AndNotStale()
    {
        var root = RepoRoot();
        var folders = SharedCopyCheck.SharedFolders(root);

        Assert.Equal(2, folders.Count);
        foreach (var folder in folders)
        {
            Assert.Empty(SharedCopyCheck.Problems(folder));
            Assert.Null(SharedCopyCheck.NewerPublishedTag(root, folder));
        }
    }
}
