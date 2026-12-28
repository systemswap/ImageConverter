using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImageConverter.Core.Imaging;
using ImageConverter.Localization;
using ImageConverter.ViewModels;

namespace ImageConverter.Ai;

/// <summary>
/// The list of clicked colours: every click of the magic wand with its colour and its own settings. The sliders belong to the
/// chosen one – the newest click until another is chosen – so each colour can be adjusted on its own at any time.
/// </summary>
/// <remarks>
/// The rows stand in the order they are applied: first everything added, then everything taken away. What is taken away
/// stays away, whatever is added or widened later; in the order of the clicks, widening a colour added after a subtraction
/// would bring the subtracted area back. "Inverted" ends such a group: clicks after it change the inverted selection.
/// </remarks>
public partial class BackgroundViewModel
{
    /// <summary>The steps of the selection as rows, in the order they are applied.</summary>
    public ObservableCollection<WandRow> WandRows { get; } = [];

    private WandRow? _wandChosen;   // the click the settings belong to; null without clicks
    private int _nextWandNumber;

    /// <summary>The click made last (or "inverted"); null without one.</summary>
    private WandRow? NewestRow => WandRows.MaxBy(r => r.Number);

    /// <summary>
    /// Where a new step belongs: a colour that is added before those taken away since the last "invert", everything else at
    /// the end.
    /// </summary>
    /// <param name="steps">The steps of the selection in the order they are applied.</param>
    /// <param name="op">What the new step does.</param>
    /// <returns>Index to insert it at.</returns>
    internal static int PlaceFor(IReadOnlyList<WandStep> steps, WandOp op)
    {
        var at = steps.Count;
        if (op == WandOp.Add) while (at > 0 && steps[at - 1].Op == WandOp.Subtract) at--;
        return at;
    }

    /// <summary>Adds a step to the list; a click becomes the chosen one.</summary>
    internal void AddRow(WandStep step)
    {
        if (step.Op == WandOp.New) WandRows.Clear();
        var row = new WandRow(this, step, ++_nextWandNumber);
        WandRows.Insert(PlaceFor(WandRows.Select(r => r.Step).ToArray(), step.Op), row);
        TakeRows(row.IsClick ? row : _wandChosen);
    }

    /// <summary>Takes a row out of the list; if it was the chosen one, the newest click left is chosen.</summary>
    private void DropRow(WandRow row)
    {
        WandRows.Remove(row);
        if (!WandRows.Any(r => r.IsClick)) WandRows.Clear();   // "inverted" alone would select everything
        TakeRows(_wandChosen is { } chosen && WandRows.Contains(chosen) ? chosen : WandRows.Where(r => r.IsClick).MaxBy(r => r.Number));
    }

    /// <summary>The rows changed: the selection takes their steps, the settings those of the chosen one.</summary>
    private void TakeRows(WandRow? chosen)
    {
        for (var i = 0; i < WandRows.Count; i++)
            WandRows[i].StartsGroup = WandRows[i].IsClick && (i == 0 || WandRows[i - 1].IsSubtracted != WandRows[i].IsSubtracted || !WandRows[i - 1].IsClick);
        WandSteps = WandRows.Select(r => r.Step).ToArray();
        Choose(chosen);
    }

    /// <summary>The settings are for this click now and show its values.</summary>
    internal void Choose(WandRow? row)
    {
        _wandChosen = row;
        foreach (var r in WandRows) r.IsChosen = ReferenceEquals(r, row);
        if (row is not { Step: var click }) return;
        var tolerance = click.Tolerance.Separate();
        _syncingWand = true;
        try
        {
            (WandColour, WandLightness) = (tolerance.Colour, tolerance.Lightness!.Value);
            WandContiguous = click.Contiguous;
            SelectedWandSample = WandSampleLabels[Math.Max(0, Array.IndexOf(WandSampleSizes, click.Sample))];
        }
        finally
        {
            _syncingWand = false;
        }
    }

    /// <summary>
    /// The settings changed: the chosen click takes them (the selection follows the slider). The chosen click, not the last
    /// step: after "Auswahl umkehren" that is no click, and the sliders were without effect (No. 139).
    /// </summary>
    private void RetuneChosen()
    {
        if (_syncingWand || _wandChosen is not { } row) return;
        row.Step = row.Step with { Tolerance = Tolerance, Contiguous = WandContiguous, Sample = WandSample };
        WandSteps = WandRows.Select(r => r.Step).ToArray();
        WandApplied = false;
        RefreshWand();
    }

    /// <summary>Takes a colour (or "inverted") out of the selection.</summary>
    internal void Remove(WandRow row)
    {
        if (IsRunning || !WandRows.Contains(row)) return;
        DropRow(row);
        if (WandRows.Count == 0) ClearWandSteps();
        WandApplied = false;
        RefreshWand();
    }

    /// <summary>The rows show the colours their clicks compare with.</summary>
    private void ColourRows(WandSelector selector)
    {
        foreach (var row in WandRows)
            row.Colour = row.IsClick && selector.ColourAt(row.Step.X, row.Step.Y, row.Step.Sample) is var (r, g, b) ? Color.FromRgb(r, g, b) : null;
    }
}

/// <summary>A row of the list of clicked colours: colour, whether it is added or taken away, and its settings.</summary>
/// <param name="owner">The tab whose list the row is in.</param>
/// <param name="step">The step it stands for.</param>
/// <param name="number">Counts the clicks: the highest one is the newest, wherever its row stands.</param>
public sealed partial class WandRow(BackgroundViewModel owner, WandStep step, int number) : ObservableObject
{
    public int Number => number;

    /// <summary>The step the row stands for.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsClick), nameof(Sign), nameof(Name), nameof(Detail))]
    public partial WandStep Step { get; set; } = step;

    /// <summary>The colour the click compares with; null for "inverted" and until it is computed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Swatch))]
    public partial Color? Colour { get; set; }

    /// <summary>The sliders are for this row.</summary>
    [ObservableProperty] public partial bool IsChosen { get; set; }

    /// <summary>The first row of the added or of the subtracted colours: carries the heading.</summary>
    [ObservableProperty] public partial bool StartsGroup { get; set; }

    /// <summary>"Hinzugefügt" or "Abgezogen".</summary>
    public string Heading => IsSubtracted ? Tr.T("Abgezogen") : Tr.T("Hinzugefügt");

    public bool IsSubtracted => Step.Op == WandOp.Subtract;

    /// <summary>A click with a colour and settings; otherwise "inverted".</summary>
    public bool IsClick => Step.Op != WandOp.Invert;

    /// <summary>The first colour is added as well: to nothing.</summary>
    public string Sign => Step.Op switch { WandOp.Subtract => "−", WandOp.Invert => "⇄", _ => "+" };

    public IBrush? Swatch => Colour is { } colour ? new ImmutableSolidColorBrush(colour) : null;

    public string Name
    {
        get
        {
            if (!IsClick) return Tr.T("Auswahl umgekehrt");
            var tolerance = Step.Tolerance.Separate();
            return Tr.T("Farbton {0:0} · Helligkeit {1:0}", tolerance.Colour, tolerance.Lightness);
        }
    }

    public string? Detail
    {
        get
        {
            if (!IsClick) return null;
            var where = Step.Contiguous ? Tr.T("zusammenhängend") : Tr.T("im ganzen Bild");
            return Step.Sample > 1 ? where + " · " + Tr.T("Mittel {0} × {0}", Step.Sample) : where;
        }
    }

    [RelayCommand] private void Choose() => owner.Choose(this);

    [RelayCommand] private void Delete() => owner.Remove(this);
}
