using Vipl.BookProof.Core;
using Vipl.BookProof.SourceModel;

namespace Vipl.BookProof.TestFixtures;

/// <summary>
/// The content selected in the draft of a real book, for the commands that edit it without a window (#646, #654). The log keeps what
/// they report. A check moves the user away to see that a late answer changes nothing.
/// </summary>
public class SelectedContent( EditingSession session, string path, CancellationToken cancellation ) : IContentEdit, IContentEditHost
{
    private long _version;

    public EditingSession Session { get; set; } = session;

    public SourceBuffer Buffer => Session.Open( BookSide.Revision, path );

    public Book Book => Session.Project.After!;

    public ValidationProfile Profile => Session.Project.Profile;

    public string Text { get; private set; } = "";

    public int Anchor { get; private set; }

    public int Active { get; private set; }

    public CancellationToken Cancellation => cancellation;

    public virtual DocumentSelection? DesignRange => null;

    /// <summary>False once the user has moved to another place while a dialog was open.</summary>
    public bool Stays { get; set; } = true;

    public bool IsCurrent => Stays && Session.ChangeVersion == _version;

    public bool OwnsDocument => Stays;

    /// <summary>Where Design puts inserted text when that is not the selection itself.</summary>
    public int? Insertion { get; set; }

    public List<string> Log { get; } = [];

    public ( int Anchor, int Active ) ReadInsertion() => ( Insertion ?? Anchor, Insertion ?? Active );

    public void Select( int anchor, int active ) => ( Anchor, Active ) = ( anchor, active );

    /// <summary>Puts the caret after the first letter of a text, or selects from there to the same place of another text.</summary>
    public void Select( string from, string? to = null )
    {
        var start = OffsetAfter( from );
        Select( start, to is null ? start : OffsetAfter( to ) );
        return;

        int OffsetAfter( string text ) => Buffer.Draft.IndexOf( text, StringComparison.Ordinal ) + 1;
    }

    /// <summary>Starts a command's edit with the text and the selection of this moment, as the window does.</summary>
    public Task RunAtSelectionAsync( string command, Func<IContentEdit, Task> edit )
    {
        Text = Buffer.Draft;
        _version = Session.ChangeVersion;
        return edit( this );
    }

    public async Task<bool> TransformAsync( Func<string, int, int, CancellationToken, SourceStructureResult> change, string status )
    {
        if ( Text != Buffer.Draft )
        {
            throw new InvalidOperationException( "The change belongs to an earlier draft" );
        }

        var result = change( Text, Anchor, Active, Cancellation );
        Session.UpdateDraft( Buffer, result.Text );
        await ShowAsync( result, status );
        return true;
    }

    public Task ShowAsync( SourceStructureResult written, string status )
    {
        Select( written.Anchor, written.Active );
        Report( status );
        return Task.CompletedTask;
    }

    public virtual void Report( string status ) => Log.Add( status );
}
