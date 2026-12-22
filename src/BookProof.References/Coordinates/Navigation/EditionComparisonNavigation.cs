namespace Vipl.BookProof.References;

/// <summary>
/// Shows the chosen edition matches in their own panes (#609). The shell supplies live pane state and selection operations.
/// A changed mapping invalidates the comparison as a whole. A hidden pane or a local draft affects only its own source.
/// </summary>
internal sealed class EditionComparisonNavigation( EditingSession session,
    Func<bool> isCurrent,
    Func<BookSide, bool> isVisible,
    Action<SourceBuffer, int, int> select,
    Func<string?> currentScan,
    Func<int, Task> showPageAsync )
{
    public async Task<string> ShowAsync( EditionComparisonChoice choice )
    {
        if ( !Current( choice ) )
            return ReferenceUiText.EditionComparisonContextChanged;

        List<string> shown = [];
        List<string> messages = [];
        foreach ( var match in choice.Matches )
        {
            var name = EditionComparisonWorkbench.SourceName( match.Witness.Kind );
            var reason = match.Witness.Side is { } side ? ShowText( side, match ) : await ShowScanAsync( match );
            if ( !Current( choice ) )
                return ReferenceUiText.EditionComparisonContextChanged;
            if ( reason is null )
            {
                shown.Add( name );
            }
            else
            {
                messages.Add( ReferenceUiText.Format( reason, name ) );
            }
        }

        if ( shown.Count > 0 )
        {
            messages.Insert( 0, ReferenceUiText.Format( ReferenceUiText.EditionComparisonShown, choice.Label, string.Join( ", ", shown ) ) );
        }
        return string.Join( " ", messages );
    }

    private bool Current( EditionComparisonChoice choice ) => isCurrent() &&
        choice.Matches.All( match => match.ComparedLibrary is null || match.ComparedLibrary == session.Project.References );

    private string? ShowText( BookSide side, ReferenceWitnessMatch match )
    {
        if ( match.Span is not { } span || !ReferenceEquals( session.BookFor( side ), match.Witness.Book ) )
            return ReferenceUiText.EditionComparisonSourceChanged;
        if ( !isVisible( side ) )
            return ReferenceUiText.EditionComparisonSourceHidden;

        var buffer = session.Open( side, span.Start.Path );
        if ( buffer.Modified || buffer.Error is not null )
            return ReferenceUiText.EditionComparisonSourceDraft;

        var end = span.End.Path == span.Start.Path ? span.End.Offset : buffer.Draft.Length;
        select( buffer, span.Start.Offset, end );
        return null;
    }

    private async Task<string?> ShowScanAsync( ReferenceWitnessMatch match )
    {
        if ( match.Pages.IsEmpty || currentScan() is not { } identity || !string.Equals( identity, match.Witness.Scan, StringComparison.OrdinalIgnoreCase ) )
            return ReferenceUiText.EditionComparisonSourceChanged;

        await showPageAsync( match.Pages[ 0 ] );
        return null;
    }
}
