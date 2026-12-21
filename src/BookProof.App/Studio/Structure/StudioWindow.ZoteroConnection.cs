using Avalonia.Automation;
using Vipl.BookProof.Zotero.Presentation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: kept. The Zotero connections belong to the application.
    private ZoteroConnectionWorkflow? _zoteroWorkflow;

    private ZoteroConnectionWorkflow ZoteroWorkflow => _zoteroWorkflow ??= new( _runtime.ReferenceProviders,
        new( () => _runtime.ZoteroDialogs.DesktopAsync( this ),
            storage => _runtime.ZoteroDialogs.WebAsync( this, storage ),
            () => _closed,
            UpdateContentCommands,
            message => GlobalStatus.Text = message ),
        OperatingSystem.IsBrowser() );

    internal ZoteroWebConnection ZoteroWeb => _runtime.ReferenceProviders.Web;

    partial void RegisterZoteroCommands()
    {
        ZoteroWorkflow.Register( _commandRouter.Register, RevisionUnavailable, BrowseZoteroLibraryAsync, UpdateZoteroRecordsAsync );
        ContentControlsChanged += ShowZoteroWebState;
    }

    /// <summary>
    /// Shows the web API's true state on its ribbon command, as help text and in the tooltip, which also appears while
    /// the command is unavailable because a key is connected.
    /// </summary>
    private void ShowZoteroWebState()
    {
        var state = ZoteroWorkflow.State.WebDescription;
        foreach ( var control in Commands.GetValueOrDefault( ZoteroCommandState.ConnectWeb ) ?? [] )
        {
            AutomationProperties.SetHelpText( control, state );
            ToolTip.SetShowOnDisabled( control, true );
            ToolTip.SetTip( control, UiText.Format( ControlsText.TwoPartDetail, CommandTip( ZoteroCommandState.ConnectWeb, UiText.ZoteroWebConnectionTitle ), state ) );
        }
    }

    /// <summary>
    /// Lets the reader search the libraries of the connected sources and adds the chosen records to the project's library as one Undo
    /// step. Records already there are kept; one whose metadata differs from the project's snapshot is left for Update records.
    /// </summary>
    private Task BrowseZoteroLibraryAsync() => _sourceEdits.RunAsync( async work =>
    {
        var workflow = new ZoteroLibraryWorkflow( _runtime.ReferenceProviders, () => work.IsCurrent && !_closed ? Session : null,
            ( libraries, project ) => _runtime.ZoteroDialogs.BrowseAsync( this, libraries, project ) );
        if ( await workflow.RunAsync( work.Token ) is { } message )
        {
            UpdateContentCommands();
            GlobalStatus.Text = message;
        }
    } );

    /// <summary>
    /// Re-reads the project's Zotero records from the connected sources and, once the reader confirmed the comparison, replaces the changed
    /// snapshots as one Undo step (#687). Citations keep their text until Refresh renders them again.
    /// </summary>
    private Task UpdateZoteroRecordsAsync() => _sourceEdits.RunAsync( async work =>
    {
        var workflow = new ZoteroMetadataRefreshWorkflow( _runtime.ReferenceProviders, () => work.IsCurrent && !_closed ? Session : null,
            refresh => _runtime.ZoteroDialogs.UpdateRecordsAsync( this, refresh ) );
        if ( await workflow.RunAsync( work.Token ) is { } message )
        {
            UpdateContentCommands();
            GlobalStatus.Text = message;
        }
    } );
}
