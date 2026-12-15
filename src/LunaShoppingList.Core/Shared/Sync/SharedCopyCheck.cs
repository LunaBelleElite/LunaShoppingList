// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace LunaPluginsLibrary.Sync;

/// <summary>Checks that a plugin's copy of the library is untouched and current. Plain file reads only.</summary>
public static class SharedCopyCheck
{
    /// <summary>The name of the manifest file in each Shared folder.</summary>
    public const string ManifestName = "library-manifest.txt";

    /// <summary>The folder name of the public library checkout that sits beside a plugin's repo.</summary>
    public const string PublicCheckoutName = "LunaPluginsLibrary-public";

    // Not a const: a plugin test reads every const as wording shown to players.
    private static readonly string TagPrefix = "refs/tags/";

    private static readonly Regex VersionName = new(@"^ver-[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+\z");
    private static readonly Regex CommitName = new(@"^[0-9a-f]{40}\z");
    private static readonly Regex HashText = new(@"^[0-9a-f]{64}\z");

    /// <summary>Finds the nearest folder, from <paramref name="startDirectory"/> upwards, that holds a solution file.</summary>
    /// <param name="startDirectory">Where to start looking.</param>
    /// <returns>The folder's full path, or null when no folder upwards holds one.</returns>
    public static string? FindRepoRoot(string startDirectory)
    {
        for (var folder = new DirectoryInfo(startDirectory); folder is not null; folder = folder.Parent)
        {
            if (folder.Exists && folder.EnumerateFiles("*.sln").Any())
            {
                return folder.FullName;
            }
        }

        return null;
    }

    /// <summary>Lists every <c>src/*/Shared</c> folder of a repo, in ordinal order.</summary>
    /// <param name="repoRoot">The repo's top folder.</param>
    /// <returns>Full paths; empty when there are none.</returns>
    public static IReadOnlyList<string> SharedFolders(string repoRoot)
    {
        var src = Path.Combine(repoRoot, "src");
        if (!Directory.Exists(src))
        {
            return Array.Empty<string>();
        }

        return Directory.EnumerateDirectories(src)
            .Select(project => Path.Combine(project, "Shared"))
            .Where(Directory.Exists)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Says what differs between a Shared folder and its manifest. Empty means the copy is untouched.</summary>
    /// <param name="sharedFolder">A folder the sync script wrote.</param>
    /// <returns>One plain sentence for each problem.</returns>
    public static IReadOnlyList<string> Problems(string sharedFolder)
    {
        var manifest = Read(sharedFolder);
        if (manifest is null)
        {
            return new[] { $"The manifest {ManifestName} is missing." };
        }

        var problems = new List<string>(manifest.Malformed);
        if (manifest.Version is null)
        {
            problems.Add("The manifest has no library-version line.");
        }

        if (manifest.Commit is null)
        {
            problems.Add("The manifest has no library-commit line.");
        }

        var present = Directory.EnumerateFiles(sharedFolder, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(sharedFolder, path).Replace('\\', '/'))
            .Where(path => path != ManifestName)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var (path, hash) in manifest.Files)
        {
            if (!present.Contains(path))
            {
                problems.Add("listed file is missing: " + path);
            }
            else if (ContentHash(File.ReadAllBytes(Path.Combine(sharedFolder, path))) != hash)
            {
                problems.Add("edited by hand: " + path);
            }
        }

        var listed = manifest.Files.Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
        problems.AddRange(present
            .Where(path => !listed.Contains(path))
            .Order(StringComparer.Ordinal)
            .Select(path => "not from the library: " + path));
        return problems;
    }

    /// <summary>The library version the manifest names, or null when it names none.</summary>
    /// <param name="sharedFolder">A folder the sync script wrote.</param>
    /// <returns>For example <c>ver-0.1.0.0</c>.</returns>
    public static string? LibraryVersion(string sharedFolder) => Read(sharedFolder)?.Version;

    /// <summary>
    /// Looks in the public library checkout beside the repo for a tag above the copy's version. Reads the
    /// tag files directly; it never runs git.
    /// </summary>
    /// <param name="repoRoot">The repo's top folder.</param>
    /// <param name="sharedFolder">A folder the sync script wrote.</param>
    /// <returns>The highest such tag, or null when none is newer, there is no checkout or the copy names no version.</returns>
    public static string? NewerPublishedTag(string repoRoot, string sharedFolder)
    {
        var copied = ParseVersion(LibraryVersion(sharedFolder));
        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(repoRoot)));
        if (copied is null || parent is null)
        {
            return null;
        }

        var git = Path.Combine(parent, PublicCheckoutName, ".git");
        if (!Directory.Exists(git))
        {
            return null;
        }

        string? newest = null;
        var highest = copied;
        foreach (var tag in TagNames(git))
        {
            var version = ParseVersion(tag);
            if (version is not null && version > highest)
            {
                highest = version;
                newest = tag;
            }
        }

        return newest;
    }

    /// <summary>SHA-256 of the bytes with every carriage return removed, in lowercase hex.</summary>
    /// <param name="bytes">A file's content.</param>
    /// <returns>64 hex characters.</returns>
    public static string ContentHash(byte[] bytes) =>
        Convert.ToHexStringLower(SHA256.HashData(bytes.Where(value => value != (byte)'\r').ToArray()));

    private static Version? ParseVersion(string? name) =>
        name is not null && VersionName.IsMatch(name) && Version.TryParse(name.AsSpan(4), out var version)
            ? version
            : null;

    private static IEnumerable<string> TagNames(string gitFolder)
    {
        var loose = Path.Combine(gitFolder, "refs", "tags");
        if (Directory.Exists(loose))
        {
            foreach (var file in Directory.EnumerateFiles(loose, "*", SearchOption.AllDirectories))
            {
                yield return Path.GetRelativePath(loose, file).Replace('\\', '/');
            }
        }

        var packed = Path.Combine(gitFolder, "packed-refs");
        if (File.Exists(packed))
        {
            foreach (var line in File.ReadLines(packed))
            {
                // "<sha> <ref>"; comment and "^" (peeled tag) lines have no ref under refs/tags/.
                var parts = line.Split(' ');
                if (parts.Length == 2 && parts[1].StartsWith(TagPrefix, StringComparison.Ordinal))
                {
                    yield return parts[1][TagPrefix.Length..];
                }
            }
        }
    }

    private static Manifest? Read(string sharedFolder)
    {
        var path = Path.Combine(sharedFolder, ManifestName);
        if (!File.Exists(path))
        {
            return null;
        }

        var manifest = new Manifest();
        var number = 0;

        // ReadLines accepts LF and CRLF, so a checkout that converts line endings still reads.
        foreach (var line in File.ReadLines(path))
        {
            number++;
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var parts = line.Split(' ');
            if (parts is ["library-version", var version] && VersionName.IsMatch(version))
            {
                manifest.Version = version;
            }
            else if (parts is ["library-commit", var commit] && CommitName.IsMatch(commit))
            {
                manifest.Commit = commit;
            }
            else if (parts is ["file", var file, var hash] && IsInside(file) && HashText.IsMatch(hash))
            {
                manifest.Files.Add((file, hash));
            }
            else
            {
                manifest.Malformed.Add($"Line {number} of the manifest is not understood: {line}");
            }
        }

        return manifest;
    }

    // A listed path is relative, uses "/", and cannot step out of the Shared folder.
    private static bool IsInside(string path) =>
        !path.Contains('\\') && !path.Contains(':') && path.Split('/').All(part => part is not ("" or "." or ".."));

    private sealed class Manifest
    {
        public string? Version { get; set; }

        public string? Commit { get; set; }

        public List<(string Path, string Hash)> Files { get; } = new();

        public List<string> Malformed { get; } = new();
    }
}
