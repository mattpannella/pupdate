using System.Text.RegularExpressions;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Pannella.TUI;

/// <summary>
/// Shown once at startup: the launch message that the classic menu anchors at the top of its header
/// (Program.LAUNCH_MESSAGE when set, otherwise a randomly-picked installed core's funding links). URLs render as clickable
/// <see cref="Link"/>s that open the default browser. Dismissed with Continue / Esc.
/// </summary>
public static class SupportModal
{
    public static void Show()
    {
        string sponsor = Program.GetLaunchMessage();

        if (string.IsNullOrWhiteSpace(sponsor))
        {
            return;
        }

        var dialog = new Dialog
        {
            Title = Program.GetLaunchMessageTitle(),
            Width = Dim.Percent(80),
            Height = Dim.Percent(55)
        };

        // URL lines become clickable links (so no blanket Enter-dismiss - Enter belongs to the
        // focused link); Esc / Continue close the dialog.
        View previous = null;

        foreach (string raw in sponsor.TrimEnd().Split('\n'))
        {
            string line = raw.Trim();

            View row = Regex.IsMatch(line, @"^https?://\S+$")
                ? new Link { Url = line }
                : new Label { Text = raw.TrimEnd(), Width = Dim.Fill(), Height = 1, CanFocus = false };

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
