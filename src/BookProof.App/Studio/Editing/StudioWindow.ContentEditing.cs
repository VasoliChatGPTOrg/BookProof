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
        RegisterFormatCommands();
        RegisterClipboardCommands();
        RegisterTypographyCommands();
        RegisterContentCommands();
        RegisterInkCommands();
        RegisterListCommands();
        RegisterLinkCommands();
        RegisterImageCommands();
        RegisterAttributeCommands();
        RegisterTableCommands();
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

    /// <summary>Confirms and commits a removal at the content selection; <paramref name="describe"/> may replace the message with a preview of the target.</summary>
    private Task RemoveContentAsync( string command,
        string name,
        string title,
        string message,
        string stale,
        string status,
        SourceRemoval remove,
        Func<ContentSelection, LatestOperation.Ticket, Task<string>>? describe = null ) =>
        ContentEdits.RemoveAsync( command,
            message,
            stale,
            status,
            remove,
            describe,
            async detail =>
        {
            var dialog = new DialogViewWindow( new ConfirmationDialog( name, StudioClasses.ConfirmChangesDialog, title, detail, ( title, ConfirmationChoice.Discard ) ) );
            return await dialog.ShowDialog<ConfirmationChoice>( this ) == ConfirmationChoice.Discard;
        } );

    private void SetContentSelection( SourceBuffer buffer, SourceStructureResult result ) =>
        StyleSelection = Selections.SetResult( buffer, result, ( source, offset ) => Linked.SourceLocation( source, offset ) );

    private void ResumeContentParagraph( SourceBuffer buffer )
    {
        var selection = State.ViewFor( buffer.Side, buffer.Path ).Selection;
        if ( selection?.Active.BlockIndex is not { } index || selection.Anchor.BlockIndex != index ||
            !Views[ buffer.Side ].TryGetDesignBlock( ( buffer.Path, index ), out var control ) || control is not EditableDesignParagraph paragraph )
            return;
        paragraph.OpenEditor( selection.Anchor.TextOffset, selection.Active.TextOffset, selection.Anchor.SourceOffset, selection.Active.SourceOffset );
    }
}
