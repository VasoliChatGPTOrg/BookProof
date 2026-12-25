namespace Vipl.BookProof.References;

/// <summary>
/// A locator choice belongs to the revision, references and drafts shown when the dialog opened.
/// Both picking a destination and opening an editor can give another operation time to replace them.
/// </summary>
internal sealed class ReferenceLocatorRequest( EditingSession session, Func<EditingSession?> currentSession )
{
    private readonly Book? _revision = session.Project.After;
    private readonly ReferenceSystemLibrary _library = session.Project.References;
    private readonly long _version = session.ChangeVersion;

    private ReferenceLocatorWorkbench? Open( ReferenceSelection? selection, Func<string, Task> copy, bool showStatus ) =>
        _revision is null || !Current() ? null : new( _revision, _library, selection, copy )
        {
            IsCurrent = Current,
            ShowStatus = showStatus
        };

    /// <summary>
    /// Opens the workbench with the reference maps of every scheme built off the UI thread (#686), so the dialog's quotation and the
    /// references at the selection read them instead of placing every coordinate while it opens. Null when the context changed meanwhile.
    /// </summary>
    public async Task<ReferenceLocatorWorkbench?> OpenAsync( ReferenceSelection? selection, Func<string, Task> copy, bool showStatus, CancellationToken ct = default )
    {
        if ( Open( selection, copy, showStatus ) is not { } workbench )
            return null;

        await workbench.PrepareAsync( ct );
        return Current() ? workbench : null;
    }

    /// <summary>
    /// Returns the status for the originating view. Once a write starts the exporter owns its
    /// completion message, including any warning about changes made during the write.
    /// </summary>
    public async Task<string?> ApplyAsync( ReferenceLocatorChoice? choice,
        Func<( string Path, int Offset, int Length ), Func<bool>, Task<bool>> showText,
        Func<Book, Task<string?>> pickDestination,
        Func<string, string, bool, Task> export )
    {
        if ( choice is null )
            return null;
        if ( _revision is null || !Current() )
            return Stale();

        if ( choice.ExportScheme is { } scheme )
        {
            var path = await pickDestination( _revision );
            if ( path is null )
                return null;
            if ( !Current() )
                return Stale();

            await export( path, scheme, choice.PageList );
            return null;
        }

        if ( choice.Start is not { } start )
            return null;
        if ( !CanSelect() )
            return Stale();

        var length = choice.End is { } end && end.Path == start.Path ? end.Offset - start.Offset : 0;
        var shown = await showText( ( start.Path, start.Offset, length ), CanSelect );
        if ( !CanSelect() )
            return Stale();
        return shown ? ReferenceUiText.Format( ReferenceUiText.ReferenceLocatorShown, choice.Label ?? "", start.Path ) : null;

        bool CanSelect() => Current() && session.FindBuffer( BookSide.Revision, start.Path ) is not { Modified: true };
    }

    private bool Current() => ReferenceEquals( currentSession(), session ) && ReferenceEquals( session.Project.After, _revision ) &&
        ReferenceEquals( session.Project.References, _library ) && session.ChangeVersion == _version;

    private string? Stale() => ReferenceEquals( currentSession(), session ) ? ReferenceUiText.ReferenceLocatorsContextChanged : null;
}
