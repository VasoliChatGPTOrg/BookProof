namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>
/// Split and floating views share the active document and its draft. The host owns native windows. Every command captures the places of the open views before it changes them, so the refresh must not capture them again.
/// </summary>
/// <param name="returnWindow">Gives the pane the caret and the place of the floating document and closes its window.</param>
public sealed class DocumentPaneCommands( Func<DocumentSurfacesSession?> current, Func<bool> pdfFocused, Action capture,
    Action returnWindow, Action<BookSide, string> activate, Func<Task> refresh, Action<string> report )
{
    private const string Right = "split-document-right";
    private const string Down = "split-document-down";
    public const string Close = "close-document-split";
    private const string FloatDocument = "float-document";
    public const string Redock = "redock-document";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( Right, nameof( DocumentSurfacesText.SplitRight ), "split" ),
        ( Down, nameof( DocumentSurfacesText.SplitDown ), "split" ),
        ( Close, nameof( DocumentSurfacesText.CloseSecondView ), "close" ),
        ( FloatDocument, nameof( DocumentSurfacesText.FloatDocument ), "document" ),
        ( Redock, nameof( DocumentSurfacesText.RedockDocument ), "dock" )
    ];

    private DocumentLocation? Active => pdfFocused() ? null : current()?.Active;

    public void Register<T>( CommandRegistry<T> router ) where T : ICommandDeclaration
    {
        router.Register( Right, () => ChangeAsync( DocumentSplitOrientation.Right ), SplitUnavailable );
        router.Register( Down, () => ChangeAsync( DocumentSplitOrientation.Down ), SplitUnavailable );
        router.Register( Close, CloseAsync, CloseUnavailable );
        router.Register( FloatDocument, () => ChangeAsync( null ), () => Active is null ? DocumentSurfacesText.SelectAnOpenBookDocumentToFloat : null );
        router.Register( Redock, RedockAsync, () => current()?.Editing?.Workspace.FloatingDocument is null ? DocumentSurfacesText.NoDocumentIsFloating : null );
    }

    private string? SplitUnavailable() => Active is null ? DocumentSurfacesText.SelectAnOpenBookDocumentToSplit : null;

    private string? CloseUnavailable() => Active is { } tab && current()?.Editing?.Workspace.SplitOf( tab.Side, tab.Path ) is not null
        ? null
        : DocumentSurfacesText.NoDocumentIsSplit;

    private async Task ChangeAsync( DocumentSplitOrientation? split )
    {
        if ( Active is not { } tab || current()?.Editing is not { } session )
            return;
        capture();
        var state = session.Workspace;
        if ( split is { } orientation )
        {
            state.Split( tab.Side, tab.Path, orientation );
        }
        else
        {
            state.Float( tab.Side, tab.Path );
        }
        var message = split is null ? DocumentSurfacesText.DocumentFloated : DocumentSurfacesText.DocumentSplitShown;
        await PublishAsync( session, ControlsText.Format( message, Path.GetFileName( tab.Path ) ) );
    }

    private async Task CloseAsync()
    {
        if ( Active is not { } tab || current()?.Editing is not { } session )
            return;
        capture();
        if ( session.Workspace.Unsplit( tab.Side, tab.Path ) )
        {
            await PublishAsync( session, DocumentSurfacesText.DocumentSplitClosed );
        }
    }

    public async Task RedockAsync()
    {
        if ( current()?.Editing is not { } session || session.Workspace.FloatingDocument is not { } floating )
            return;
        capture();
        returnWindow();
        session.Workspace.FloatingDocument = null;
        activate( floating.Side, floating.Path );
        await PublishAsync( session, ControlsText.Format( DocumentSurfacesText.DocumentRedocked, Path.GetFileName( floating.Path ) ) );
    }

    private async Task PublishAsync( EditingSession session, string message )
    {
        session.Touch();
        await refresh();
        if ( ReferenceEquals( current()?.Editing, session ) )
        {
            report( message );
        }
    }
}
