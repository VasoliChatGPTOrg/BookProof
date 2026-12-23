namespace Vipl.BookProof.Formatting;

/// <summary>The book and the selection a style operation started with.</summary>
public sealed record StyleTarget( EditingSession Session, Book Book, long Version, ParagraphSelection? Selection );

/// <summary>
/// What an operation on the book's styles needs from the workspace that hosts it: the session and the selection it
/// changes, and the place it reports to.
/// </summary>
public interface IStyleTargetHost
{
    EditingSession Session { get; }

    /// <summary>Whether the workspace has closed, so a late answer must change nothing.</summary>
    bool Closed { get; }

    ParagraphSelection? StyleSelection { get; set; }

    void Report( string status );

    /// <summary>Shows the changed book; a structure change also captures the reading positions again.</summary>
    Task RefreshAsync( bool structureChanged );
}

/// <summary>The style selected by the library or by creating a style from a paragraph.</summary>
public interface IStyleSelectionHost : IStyleTargetHost
{
    string SelectedStyleId { get; set; }
}

/// <summary>
/// Captures the book a style operation was asked for, tells whether an answer still belongs to it and shows the
/// result. Every workflow of the style library and the book designs starts and ends here.
/// </summary>
public sealed class BookStyleTargets( IStyleTargetHost host )
{
    public StyleTarget Capture() => new( host.Session,
        host.Session.Project.After ?? throw new BookOperationRefusedException( ControlsText.OpenARevisionEPUBFirst ),
        host.Session.ChangeVersion, host.StyleSelection );

    public bool IsCurrent( StyleTarget target ) => !host.Closed && ReferenceEquals( host.Session, target.Session )
        && ReferenceEquals( target.Book, host.Session.Project.After ) && target.Version == host.Session.ChangeVersion;

    /// <summary>Shows the result of an operation on <paramref name="target"/>, keeping its selection on the new revision of its document.</summary>
    public async Task CompleteAsync( StyleTarget target, string message, bool structureChanged = true )
    {
        if ( host.Closed || !ReferenceEquals( host.Session, target.Session ) )
            return;
        if ( target.Selection is { } selection && host.StyleSelection == selection )
        {
            host.StyleSelection = selection with
            {
                Revision = host.Session.Open( selection.Side, selection.Path ).Revision
            };
        }

        await host.RefreshAsync( structureChanged );
        host.Report( message );
    }
}
