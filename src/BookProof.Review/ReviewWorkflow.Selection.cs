namespace Vipl.BookProof.Review;

/// <summary>The change the review works on, with the list, the correction and the details that show it.</summary>
public sealed partial class ReviewWorkflow
{
    /// <summary>The change that decisions, corrections and navigation apply to.</summary>
    public TextChange? Selected { get; private set; }

    public CorrectionPanel Correction { get; } = new( names,
        host.State.Mode == WorkMode.Compare,
        WrappingRow( host.Command( ReviewCommands.Restore, ReviewText.RestoreOriginal, "restore", false ),
            host.Command( ReviewCommands.Apply, ReviewText.ApplyNext, "apply-next", true ),
            host.Command( ChangeQueueCommands.Reviewed, ReviewText.MarkReviewed, "reviewed", false ) ) );

    /// <summary>The place of the selected change among the visible ones.</summary>
    public TextBlock Position { get; } = Text( "", StudioClasses.Muted );

    private Comparison? Comparison => host.Analysis.Comparison;

    private bool Current => host.Analysis.IsComparisonCurrent( host.Session.Project );

    private bool DraftsPending => host.Session.Buffers.Any( buffer => buffer is { Side: BookSide.Revision, Modified: true } );

    /// <summary>Navigates to a change the user chooses. A refresh of the list selects a change without it.</summary>
    public void Attach() => host.Changes.Attach( () => host.Rendering.Suppressed, Select, host.Navigate, () => Refilter() );

    private void Select( TextChange? change )
    {
        Selected = change;
        ShowSelection();
    }

    /// <summary>Remembers the selected change before an analysis replaces the comparison.</summary>
    public ComparisonSelection CaptureSelection() => new( Comparison, Selected, host.Analysis.ComparedOriginal );

    /// <summary>Selects the remembered change in the new comparison and returns whether it was lost.</summary>
    public bool RestoreSelection( ComparisonSelection previous )
    {
        ( Selected, var lost ) = previous.Restore( host.Session.Project, Comparison );
        Refilter( !lost );
        return lost;
    }

    public void ForgetSelection() => Selected = null;

    /// <summary>Lists the changes that match the filter and keeps the selected one while it matches.</summary>
    public void Refilter( bool selectFirst = true )
    {
        var workspace = host.State;
        foreach ( var menu in ( host.Commands.GetValueOrDefault( ChangeQueueCommands.Group ) ?? [] ).OfType<MenuItem>() )
        {
            menu.IsChecked = workspace.GroupChangesByFile;
        }

        var rebuilding = host.Rendering.Suppressed;
        using ( host.Rendering.Enter() )
        {
            Selected = host.Changes.Refresh( Comparison, host.Session.Project.Reviewed, workspace.SkippedChanges.ToHashSet( StringComparer.Ordinal ),
                workspace.GroupChangesByFile, Selected, selectFirst, workspace.RestoredChanges.Count );
        }
        ShowCurrency();
        if ( !rebuilding )
        {
            ShowSelection();
        }
    }

    /// <summary>States how many changes the list shows and whether the comparison still describes the book.</summary>
    public void ShowCurrency()
    {
        var comparable = Comparison is not null || host.Session.Project is { Before: not null, After: not null };
        host.Changes.ShowCurrency( Comparison?.Changes.Count ?? 0, DraftsPending, comparable && !Current, host.DraftSummary );
        RefreshAvailability();
    }

    public void ShowSelection()
    {
        ShowDetails();
        Correction.ShowChange( Selected, Comparison?.Changes.Count ?? 0, host.Session.Project, host.Commands, host.Announce );
        RefreshAvailability();
        CorrectionPanel.ShowPosition( host.Changes.Results, Position, host.Commands, host.Shortcut );
    }

    /// <summary>Describes the sources and the PDF evidence of the selected change, with the outcome of a navigation to it.</summary>
    public void ShowDetails( string? navigation = null )
    {
        var ( verification, stale ) = host.ReadVerification();
        host.ShowDetails( Selected is { } change && Comparison is { } comparison
            ? ChangeEvidenceText.Describe( change, comparison, DraftsPending, verification, stale, navigation )
            : null );
    }
}
