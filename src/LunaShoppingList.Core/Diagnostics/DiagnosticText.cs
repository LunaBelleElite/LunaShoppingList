namespace LunaShoppingList.Core;

/// <summary>The words of the Settings tab's support log section.</summary>
public static class DiagnosticText
{
    /// <summary>The tab's label.</summary>
    public const string Tab = "Settings";

    /// <summary>The section heading.</summary>
    public const string Heading = "Support log";

    /// <summary>The line under the heading.</summary>
    public const string Intro = "Nothing is sent by the plugin. You pass the file on yourself.";

    /// <summary>The label above the note box.</summary>
    public const string NoteLabel = "What went wrong? (optional)";

    /// <summary>The button that writes the report.</summary>
    public const string CreateButton = "Create support log";

    /// <summary>Shown while the report is being made.</summary>
    public const string Creating = "Creating the support log...";

    /// <summary>The line before the saved file's path.</summary>
    public const string SavedLabel = "Support log saved to:";

    /// <summary>The button that opens the report's folder.</summary>
    public const string OpenFolderButton = "Open folder";

    /// <summary>The button that copies the report's path.</summary>
    public const string CopyPathButton = "Copy path";

    /// <summary>Shown after the path was copied.</summary>
    public const string Copied = "Path copied.";

    /// <summary>Shown when the folder could not be opened.</summary>
    public const string OpenFolderFailed = "The folder could not be opened. Copy the path and open it yourself.";

    /// <summary>The failure line.</summary>
    /// <param name="reason">Why; blank reads as "unknown error".</param>
    public static string Failed(string? reason) =>
        "The support log could not be written: " + (string.IsNullOrWhiteSpace(reason) ? "unknown error" : reason.Trim());
}

/// <summary>What happened when a report was written.</summary>
/// <param name="Ok">True when the file was written.</param>
/// <param name="Path">The written file's full path; null when it failed.</param>
/// <param name="Error">Why it failed; null when it worked.</param>
public sealed record DiagnosticWriteResult(bool Ok, string? Path, string? Error)
{
    /// <summary>A written report.</summary>
    public static DiagnosticWriteResult Written(string path) => new(true, path, null);

    /// <summary>A report that could not be written.</summary>
    public static DiagnosticWriteResult Failed(string error) => new(false, null, string.IsNullOrWhiteSpace(error) ? "unknown error" : error);
}
