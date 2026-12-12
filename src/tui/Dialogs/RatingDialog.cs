using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Pannella.Helpers;
using Pannella.Models.OpenFPGA_Cores_Inventory.V3;
using Pannella.Models.Ratings;
using Pannella.Services;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Pannella.TUI;

public static class RatingDialog
{
    public static void Show(Core core)
    {
        if (core == null)
        {
            return;
        }

        var dialog = new Dialog
        {
            Title = $"Rate {core.id}",
            Width = Dim.Percent(70),
            Height = Dim.Percent(80)
        };

        dialog.HotKeySpecifier = TuiPrompts.NoHotKey;

        var body = new ScrollableBody { X = 0, Y = 0, Width = Dim.Fill(), Height = Dim.Fill() };

        void AddText(string text)
        {
            body.Measure(text);
            body.AddRow(new Label { Text = text ?? string.Empty, CanFocus = false });
        }

        var questions = RatingsService.Questions;

        if (!RatingsService.CanRate(core))
        {
            AddText("Local cores aren't in the inventory, so they can't be rated.");
        }
        else if (!RatingsService.Loaded || questions.Count == 0)
        {
            AddText(RatingsService.Loading ? "Ratings are still loading. Go make a sandwich" : RatingsService.UNAVAILABLE);
        }
        else
        {
            foreach (var question in questions)
            {
                AddQuestion(core, question, body, AddText);
                AddText(string.Empty);
            }
        }

        body.Finish();
        dialog.Add(body);

        var close = new Button { Text = "_Close" };
        close.Accepting += (_, e) =>
        {
            e.Handled = true;
            TuiHost.RequestStop();
        };

        dialog.AddButton(close);

        dialog.Initialized += (_, _) => TuiHost.AddTimeout(TimeSpan.Zero, () =>
        {
            body.SetFocus();
            return false;
        });

        TuiHost.Run(dialog);
    }
    internal static Action AddResults(Core core, RatingQuestion question, ScrollableBody body, Action<string> addText)
    {
        addText($"{question.prompt ?? question.label ?? question.key}");

        var summary = new Label { CanFocus = false };
        body.AddRow(summary);

        var lines = RatingsText.Breakdown(core.id, question)
            .Select(_ => new Label { CanFocus = false })
            .ToList();

        foreach (var line in lines)
        {
            body.AddRow(line);
        }

        var mine = new Label { CanFocus = false };
        body.AddRow(mine);

        void Refresh()
        {
            summary.Text = $"  {RatingsText.Summary(core.id, question)}";
            body.Measure(summary.Text);

            var breakdown = RatingsText.Breakdown(core.id, question);

            for (int i = 0; i < lines.Count && i < breakdown.Count; i++)
            {
                lines[i].Text = $"  {breakdown[i]}";
                body.Measure(lines[i].Text);
            }

            mine.Text = $"  Your answer: {RatingsText.Mine(core.id, question)}";
        }

        Refresh();

        return Refresh;
    }

    private static void AddQuestion(Core core, RatingQuestion question, ScrollableBody body, Action<string> addText)
    {
        var showResults = AddResults(core, question, body, addText);
        var choices = question.choices;

        int? MineIndex()
        {
            string mine = RatingsService.GetMine(core.id, question.key);
            int index = choices.FindIndex(choice => choice.key == mine);
            return index < 0 ? null : index;
        }

        // Plain Views default to CanFocus = false, which would make everything inside unreachable.
        var answerRow = new View { CanFocus = true };
        var selector = new OptionSelector
        {
            X = 2,
            Y = 0,
            Width = Dim.Fill(),
            Orientation = Orientation.Horizontal,
            Labels = choices.Select(choice => RatingsText.ChoiceLabel(question, choice)).ToArray(),
            Value = MineIndex()
        };
        answerRow.Add(selector);
        body.AddRow(answerRow);
        body.Measure(new string(' ', 3) + string.Concat(selector.Labels.Select(label => $"☐ {label}    ")));

        var actionRow = new View { CanFocus = true };
        var save = new Button { X = 1, Y = 0, Text = "Sa_ve" };
        var withdraw = new Button { X = Pos.Right(save) + 1, Y = 0, Text = "_Withdraw" };
        var status = new Label { X = Pos.Right(withdraw) + 2, Y = 0, Width = Dim.Fill() };
        actionRow.Add(save, withdraw, status);
        body.AddRow(actionRow);

        bool busy = false;

        void Submit(string choice)
        {
            if (busy)
            {
                return;
            }

            busy = true;
            status.Text = "Saving...";

            Task.Run(() => RatingsService.Rate(core.id, question.key, choice)).ContinueWith(task =>
                TuiHost.Invoke(() =>
                {
                    busy = false;
                    status.Text = task.IsFaulted ? RatingsService.UNAVAILABLE : task.Result.Message;
                    selector.Value = MineIndex();
                    showResults();
                }));
        }

        save.Accepting += (_, e) =>
        {
            e.Handled = true;

            if (selector.Value is { } index && index >= 0 && index < choices.Count)
            {
                Submit(choices[index].key);
            }
            else
            {
                status.Text = "Pick an answer first.";
            }
        };

        withdraw.Accepting += (_, e) =>
        {
            e.Handled = true;

            if (RatingsService.GetMine(core.id, question.key) == null)
            {
                status.Text = "Nothing to withdraw.";
                return;
            }

            Submit(string.Empty);
        };
    }
}
