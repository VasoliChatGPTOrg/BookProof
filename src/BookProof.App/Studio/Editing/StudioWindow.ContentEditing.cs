using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow : IContentCommandHost
{
    Task<T> IContentCommandHost.ShowAsync<T>( DialogView view ) => DialogViewWindow.ShowAsync<T>( this, view );

    Task<string?> IContentCommandHost.PickAsync( string title, string[] patterns ) => _runtime.Storage.PickAsync( StorageProvider, title, patterns );

    Task<bool> IContentCommandHost.OpenAsync( Uri address ) => _runtime.ExternalLinks.OpenAsync( this, address );

    // Subscribers belong to this window and attach once, alongside their commands.
    private event Action? ContentRefreshing;

    private event Action? ContentControlsChanged;

    private StackPanel ContentCommandControls( IEnumerable<string> ids ) => Row( ids
        .Select( id =>
    {
        var definition = StudioCommandCatalog.Definitions.Single( definition => definition.Id == id );
        return IconCommand( id, definition.Title, definition.Icon! );
    } )
        .ToArray() );

    private string? ContentEditingUnavailable() => ContentEdits.Unavailable( true, UiText.Lookup );

    private string? ContentSelectionUnavailable() => ContentEdits.Unavailable( false, UiText.Lookup );

    private void RegisterEditingCommands()
    {
        RegisterInlineFormattingCommands();
        RegisterFontCommands();
        RegisterParagraphCommands();
        RegisterClipboardCommands();
        new TypographyCommands( FormattingAdapter ).Register( _commandRouter );
        RegisterProofingCommands();
        RegisterContentCommands();
        RegisterInkCommands();
        RegisterRichContentCommands();
        RegisterAttributeCommands();
    }

    private void UpdateContentCommands()
    {
        if ( !_actionsAttached )
            return;
        ContentRefreshing?.Invoke();
        UpdateCommandAvailability( ContentChangeCommands );
        ContentControlsChanged?.Invoke();
    }

    internal ImmutableArray<string> ContentChangeCommands => _commandRouter.ContentChangeCommands;

    internal ImmutableArray<IStudioContentCommand> ContentCommands => _runtime.ContentCommands.Handlers;

    private void RegisterContentCommands()
    {
        var commands = _runtime.ContentCommands;
        _commandRouter.Register( [ .. commands.Ids ],
            id => ContentEdits.RunDialogAsync( id,
                ( context, work ) =>
        {
            var input = context.Selection;
            if ( commands.Resolve( id, ContentScope( input.Source.Buffer ) ) is { } command )
            {
                return command.ExecuteAsync( new( this,
                    input.Source.Text,
                    input.Range.Anchor,
                    input.Range.Active,
                    work,
                    () => Selections.OwnsSource( input.Source ) && input.Source.DraftUnchanged,
                    status => GlobalStatus.Text = status ) );
            }

            GlobalStatus.Text = UiText.ContentCommandUnavailableForSource;
            return Task.CompletedTask;
        } ),
            id => ContentSelectionUnavailable() ??
            ( commands.Resolve( id, ContentScope( ActiveBuffer! ) ) is null ? UiText.ContentCommandUnavailableForSource : null ) );
    }

    private static ContentCommandScope ContentScope( SourceBuffer buffer ) =>
        buffer.ReadOnly ? ContentCommandScope.ReadOnly : ContentCommandScope.Writable;

    private void SetContentSelection( SourceBuffer buffer, SourceStructureResult result ) =>
        StyleInspector.StyleSelection = Selections.SetResult( buffer, result, Linked.SourceLocation );
}
