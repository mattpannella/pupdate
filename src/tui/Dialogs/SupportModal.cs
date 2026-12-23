using System;
using System.Text.RegularExpressions;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Pannella.TUI;

/// <summary>
/// Startup dialog: an unseen announcement, otherwise a random core's funding links.
/// </summary>
public static class SupportModal
{
    public static void Show()
    {
        var announcement = Program.PendingAnnouncement();

        if (announcement != null)
        {
            ShowMessage(string.IsNullOrWhiteSpace(announcement.title) ? "Announcement" : announcement.title,
                announcement.message);
            Program.MarkAnnouncementSeen(announcement);
            return;
        }

        string sponsor = Program.GetRandomSponsorLinks();

        if (!string.IsNullOrWhiteSpace(sponsor))
        {
            ShowMessage("Support the Developers", sponsor);
        }
    }

    private static void ShowMessage(string title, string message)
    {
        var screen = TuiHost.App.Screen;
        int width = Math.Max(40, screen.Width * 8 / 10);

        string[] lines = Program.WrapText(message.Trim(), width - 4).Split('\n');

        var dialog = new Dialog
        {
            Title = title,
            Width = width,
            Height = Dim.Auto(DimAutoStyle.Auto, maximumContentDim: Math.Max(3, screen.Height - 10)),
            HotKeySpecifier = TuiPrompts.NoHotKey
        };

        // URL lines become clickable links (so no blanket Enter-dismiss - Enter belongs to the
        // focused link); Esc / Continue close the dialog.
        View previous = null;

        foreach (string raw in lines)
        {
            string line = raw.Trim();

            View row = Regex.IsMatch(line, @"^https?://\S+$")
                ? new Link { Url = line }
                : new Label
                {
                    Text = raw.TrimEnd(), Width = Dim.Fill(), Height = 1, CanFocus = false,
                    HotKeySpecifier = TuiPrompts.NoHotKey
                };

            row.X = 1;
            row.Y = previous == null ? 0 : Pos.Bottom(previous);

            dialog.Add(row);
            previous = row;
        }

        var ok = new Button { Text = "_Continue" };
        ok.Accepting += (_, e) =>
        {
            e.Handled = true;
            TuiHost.RequestStop();
        };

        dialog.AddButton(ok);

        TuiHost.Run(dialog);
    }
}
