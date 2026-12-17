using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using LunaPluginsLibrary.Sync;

namespace LunaShoppingList.Core.Tests.Sync;

/// <summary>Every table is drawn through the library's SortableTable, so no plugin file begins a raw ImGui table.</summary>
public class TableSourceGuardTests
{
    private static string RepoRoot([CallerFilePath] string here = "") => SharedCopyCheck.FindRepoRoot(Path.GetDirectoryName(here)!)!;

    [Fact]
    public void OnlyTheSyncedLibraryCopy_BeginsTables()
    {
        var src = Path.Combine(RepoRoot(), "src");
        var shared = $"{Path.DirectorySeparatorChar}Shared{Path.DirectorySeparatorChar}";
        // Also catches "BeginTable (" and a line break before the bracket, which ImGui accepts just the same.
        var pattern = new Regex(@"\bBeginTable\w*\s*\(");
        var offenders = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => !f.Contains(shared))
            .Where(f => pattern.IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(src, f))
            .ToList();

        Assert.Empty(offenders);
    }
}
