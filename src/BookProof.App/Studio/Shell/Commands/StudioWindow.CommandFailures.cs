using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The entry point for asynchronous work that an event starts; a failure reaches the status line and the report.</summary>
    internal EventWork Events => field ??= new( ReportEventFailure );

    /// <summary>Starts a command from an event; <see cref="ExecuteAsync"/> reports its own failures.</summary>
    private void StartCommand( string id ) => Events.Start( () => ExecuteAsync( id ) );

    internal void ReportEventFailure( Exception error ) => ShowOperationFailure( error, UiText.InterfaceEventOperation );

    private string? OperationFailure( Exception error, string operation, string? expectedContext = null )
        => _runtime.Failures.Describe( error, operation, expectedContext );

    private void ShowOperationFailure( Exception error, string operation, string? expectedContext = null )
    {
        if ( OperationFailure( error, operation, expectedContext ) is { } message )
        {
            _status.ShowFailure( message );
            Announcer.Announce( AnnouncementTopic.Outcome, message );
        }
    }

    private string CommandTitle( string id ) => id switch
    {
        _ when id.StartsWith( CharacterChoices.FontFamilyCommandPrefix, StringComparison.Ordinal ) => DocumentSurfacesText.Font,
        _ when id.StartsWith( CharacterChoices.FontSizeCommandPrefix, StringComparison.Ordinal ) => FormattingText.FontSize,
        _ when id.StartsWith( StyleCommands.UpdatePrefix, StringComparison.Ordinal ) => FormattingText.UpdateStyleFromSelection,
        _ when id.StartsWith( StyleCommands.SelectPrefix, StringComparison.Ordinal ) => FormattingText.Styles,
        _ => _commandRouter.TitleOf( id, Commands ) ?? id
    };
}
