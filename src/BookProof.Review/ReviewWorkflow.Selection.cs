namespace Vipl.BookProof.Review;

/// <summary>The change the review works on, with the list, the correction and the details that show it.</summary>
public sealed partial class ReviewWorkflow
{
    /// <summary>The comparison whose changes the list shows. The workspace can already have a newer one that the list has yet to show.</summary>
    private Comparison? _listed;

    /// <summary>The change that decisions, corrections and navigation apply to.</summary>
    public TextChange? Selected { get; private set; }

    public CorrectionPanel Correction { get; } = new( names,
        host.State.Mode == WorkMode.Compare,
        WrappingRow( host.Command( ReviewCommands.Restore, ReviewText.RestoreOriginal, "restore", false ),
            host.Command( ReviewCommands.Apply, ReviewText.ApplyNext, "apply-next", true ),
            host.Command( ChangeQueueCommands.Reviewed, ReviewText.MarkReviewed, "reviewed", false ) ) );

    /// <summary>The place of the selected change among the visible ones.</summary>
    public TextBlock Position { get; } = Text( "", StudioClasses.Muted );

    private bool Current => host.Analysis.IsComparisonCurrent( host.Session.Project );

    private DraftCoverage Drafts => host.Session.Buffers.Any( buffer => buffer is { Side: BookSide.Revision, Modified: true } )
        ? host.ComparesDrafts ? DraftCoverage.Compared : DraftCoverage.Waiting
        : DraftCoverage.None;

    /// <summary>Navigates to a change the user chooses. A refresh of the list selects a change without it.</summary>
    public void Attach() => host.Changes.Attach( () => host.Rendering.Suppressed, Select, host.Navigate, () => Refilter() );

    private void Select( TextChange? change )
    {
        Selected = change;
        ShowSelection();
    }

    /// <summary>Remembers the selected change before an analysis replaces the comparison.</summary>
    public ComparisonSelection CaptureSelection() => new( _listed, Selected, host.Analysis.ComparedOriginal );

    /// <summary>Selects the remembered change in the new comparison and returns whether it was lost.</summary>
    /// <param name="previous">The comparison and its selected change before the new one.</param>
    /// <param name="selectFirst">Whether the first change is selected where none was.</param>
    public bool RestoreSelection( ComparisonSelection previous, bool selectFirst = true )
    {
        _listed = host.Comparison;
        ( Selected, var lost ) = previous.Restore( host.Session.Project, _listed );
        Refilter( selectFirst && !lost );
        return lost;
    }

    /// <summary>
    /// Lists the changes of a comparison that replaced the listed one while the reader works on, as it does at every typing pause (#739). The
    /// selected change and a correction that was begun stay, and nothing is announced. The details say when the selected change is gone, because the
    /// status line still holds the outcome of the last command.
    /// </summary>
    public void ShowComparison()
    {
        bool lost;
        using ( host.Rendering.Enter() )
        {
            lost = RestoreSelection( CaptureSelection(), false );
        }
        ShowSelection( false );
        if ( lost )
        {
            host.ShowDetails( ReviewText.TheSelectedChangeNoLongerHasAUniqueOriginal );
        }
    }

    public void ForgetSelection()
    {
        Selected = null;
        _listed = null;
        Correction.Forget();
    }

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
            Selected = host.Changes.Refresh( _listed, host.Session.Project.Reviewed, workspace.SkippedChanges.ToHashSet( StringComparer.Ordinal ),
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
        var comparable = _listed is not null || host.Session.Project is { Before: not null, After: not null };
        host.Changes.ShowCurrency( _listed?.Changes.Count ?? 0, Drafts, comparable && !Current, host.DraftSummary );
        RefreshAvailability();
    }

    public void ShowSelection() => ShowSelection( true );

    private void ShowSelection( bool announces )
    {
        ShowDetails();
        Correction.ShowChange( Selected, _listed?.Changes.Count ?? 0, host.Session.Project, host.Commands, announces ? host.Announce : null );
        RefreshAvailability();
        CorrectionPanel.ShowPosition( host.Changes.Results, Position, host.Commands, host.Shortcut );
    }

    /// <summary>Describes the sources and the PDF evidence of the selected change, with the outcome of a navigation to it.</summary>
    public void ShowDetails( string? navigation = null )
    {
        var ( verification, stale ) = host.ReadVerification();
        host.ShowDetails( Selected is { } change && _listed is { } comparison
            ? ChangeEvidenceText.Describe( change, comparison, Drafts, verification, stale, navigation )
            : null );
    }
}
