using Vipl.BookProof.UI.Diagnostics;

namespace Vipl.BookProof.References;

/// <summary>What the canonical labels need from the workspace that draws them.</summary>
public interface IReferenceMarkHost
{
    EditingSession Session { get; }

    /// <summary>Whether the workspace has closed, so a late answer must change nothing.</summary>
    bool Closed { get; }

    EventWork Events { get; }

    /// <summary>The offset of a place in the document's source as its editor shows it.</summary>
    int SourceOffset( SourceBuffer buffer, DocumentLocation location );

    /// <summary>Draws the labels again in the open Code and Design views.</summary>
    void RedrawMarks();

    /// <summary>Shows the place of the caret in the status bar again.</summary>
    void UpdatePosition();
}

/// <summary>
/// The canonical labels of the committed revision where one workspace shows them: at the caret in the status bar (#608) and beside the
/// text in Code and Design (#686 "inline Design/Code markers"). Both are choices of the reader kept in the project, off until chosen.
/// </summary>
public sealed class ReferenceMarks( IReferenceMarkHost host )
{
    private readonly ReferencePositionStatus _status = new();

    /// <summary>The marks last handed to drawing for each revision document, kept while the labels they were made from stand.</summary>
    private readonly Dictionary<string, ( ImmutableArray<ReferenceInlineMarker> Labels, SourceMark[] Marks )> _drawn = new( StringComparer.Ordinal );

    private EditingSession? _preparing;

    public bool StatusVisible => ReferenceViewChoices.StatusVisible( host.Session.Project );

    public bool InlineVisible => ReferenceViewChoices.InlineVisible( host.Session.Project );

    /// <summary>Keeps the reader's two choices with the project and shows them; the text to report when one could not be kept.</summary>
    public string? Choose( ReviewProject project, bool showStatus, bool showInline )
    {
        var status = showStatus == StatusVisible || ReferenceViewChoices.ShowStatus( project, showStatus );
        host.UpdatePosition();
        if ( showInline == InlineVisible )
            return status ? null : ReferenceUiText.ReferenceLocatorStatusNotStored;

        var inline = ReferenceViewChoices.ShowInline( project, showInline );
        host.RedrawMarks();
        return !status ? ReferenceUiText.ReferenceLocatorStatusNotStored : inline ? null : ReferenceUiText.ReferenceLocatorInlineNotStored;
    }

    /// <summary>
    /// The canonical references at a revision place for the status bar, when the reader chose to show them: none for the original, a
    /// pending or invalid draft (whose offsets are not the committed text) or a resource outside the reading order. The maps are built
    /// off the UI thread and kept until the book or its references change.
    /// </summary>
    public async Task<ImmutableArray<string>> LabelsAsync( BookSide side, string path, DocumentLocation location, CancellationToken ct )
    {
        if ( !StatusVisible || side != BookSide.Revision )
            return [];

        var session = host.Session;
        var offset = session.FindBuffer( side, path ) is { } buffer ? host.SourceOffset( buffer, location ) : location.SourceOffset;
        return offset is { } start ? await _status.LabelsAsync( session, path, start, ct ) : [];
    }

    /// <summary>
    /// The canonical labels to draw in a document as Code and Design show it now: none unless the reader chose them, none for the
    /// original, and none for a pending or invalid draft, whose offsets are not the committed text. Drawing cannot wait, so labels
    /// whose maps are not built yet are prepared off the UI thread and drawn when they are ready.
    /// </summary>
    public IReadOnlyList<SourceMark> In( SourceBuffer buffer )
    {
        if ( buffer.Side != BookSide.Revision || !InlineVisible )
            return [];
        if ( !_status.TryPreparedMarkers( host.Session, buffer.Path, out var labels ) )
        {
            Prepare();
            return [];
        }
        if ( _drawn.TryGetValue( buffer.Path, out var drawn ) && drawn.Labels == labels )
            return drawn.Marks;

        SourceMark[] marks = [ .. labels.Select( label => new SourceMark( label.Offset, label.Label, label.Ambiguous ) ) ];
        _drawn[ buffer.Path ] = ( labels, marks );
        return marks;
    }

    /// <summary>Builds the maps of the present book and references once, however many views ask while they are built, then draws the labels.</summary>
    private void Prepare()
    {
        var session = host.Session;
        if ( ReferenceEquals( _preparing, session ) )
            return;

        _preparing = session;
        host.Events.Start( async () =>
        {
            // Drawing asked for the labels: they are drawn again after it, never from inside it, however soon the maps are ready.
            await Task.Yield();
            try
            {
                await _status.PrepareAsync( session );
            }
            finally
            {
                if ( ReferenceEquals( _preparing, session ) )
                {
                    _preparing = null;
                }
            }

            // A book or references replaced while the maps were built are asked for again by this redraw.
            if ( !host.Closed && ReferenceEquals( session, host.Session ) )
            {
                host.RedrawMarks();
            }
        } );
    }

    /// <summary>Draws the labels of the changed document again while they are shown.</summary>
    public void RedrawShown()
    {
        if ( InlineVisible )
        {
            host.RedrawMarks();
        }
    }

    /// <summary>The marks kept for drawing belong to one session's documents.</summary>
    public void Forget()
    {
        _drawn.Clear();
        _preparing = null;
    }
}
