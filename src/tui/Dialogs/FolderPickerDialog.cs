using System;
using System.IO;
using Terminal.Gui.Views;

namespace Pannella.TUI;

/// <summary>
/// Folder browser built on Terminal.Gui's <see cref="OpenDialog"/>. The path box at the top still
/// accepts a typed or pasted path. Returns the chosen folder, or null when cancelled.
/// </summary>
internal static class FolderPickerDialog
{
    public static string Show(string title, string startFolder)
    {
        var dialog = new OpenDialog
        {
            Title = title,
            OpenMode = OpenMode.Directory,
            MustExist = true,
            AllowsMultipleSelection = false,
            Path = !string.IsNullOrWhiteSpace(startFolder) && Directory.Exists(startFolder)
                ? startFolder
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };

        // Run directly: TuiHost.Run's dialog border tweak doesn't suit the file dialog's own layout.
        TuiHost.App.Run(dialog);

        // Path keeps the starting folder when cancelled.
        string result = dialog.Canceled ? null : dialog.Path;
        dialog.Dispose();

        return result;
    }
}
