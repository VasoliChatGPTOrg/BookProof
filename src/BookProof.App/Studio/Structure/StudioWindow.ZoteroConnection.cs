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
        ContentControlsChanged += ShowZoteroState;
    }

    /// <summary>
    /// Shows the true state of Zotero Desktop and of the web API on the ribbon command that connects each, as help text and in the
    /// tooltip, which also appears while the command is unavailable because a key is connected.
    /// </summary>
    private void ShowZoteroState()
    {
        var state = ZoteroWorkflow.State;
        ShowOn( ZoteroCommandState.Desktop, UiText.ZoteroConnectionTitle, state.DesktopDescription );
        ShowOn( ZoteroCommandState.ConnectWeb, UiText.ZoteroWebConnectionTitle, state.WebDescription );
        return;

        void ShowOn( string id, string title, string description )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                AutomationProperties.SetHelpText( control, description );
                ToolTip.SetShowOnDisabled( control, true );
                ToolTip.SetTip( control, UiText.Format( ControlsText.TwoPartDetail, CommandTip( id, title ), description ) );
            }
        }
    }

    /// <summary>
    /// Lets the reader search the libraries of the connected sources and adds the chosen records to the project's library as one Undo
    /// step. Records already there are kept; one whose metadata differs from the project's snapshot is left for Update records.
    /// </summary>
    private Task BrowseZoteroLibraryAsync() => RunZoteroRecordsAsync( updateMetadata: false );

    /// <summary>
    /// Re-reads the project's Zotero records from the connected sources and, once the reader confirmed the comparison, replaces the changed
    /// snapshots as one Undo step (#687). Citations keep their text until Refresh renders them again.
    /// </summary>
    private Task UpdateZoteroRecordsAsync() => RunZoteroRecordsAsync( updateMetadata: true );

    private Task RunZoteroRecordsAsync( bool updateMetadata ) => _sourceEdits.RunAsync( async work =>
    {
        var providers = _runtime.ReferenceProviders;
        var result = updateMetadata
            ? new ZoteroMetadataRefreshWorkflow( providers, Current, refresh => _runtime.ZoteroDialogs.UpdateRecordsAsync( this, refresh ) ).RunAsync( work.Token )
            : new ZoteroLibraryWorkflow( providers, Current, ( libraries, project ) => _runtime.ZoteroDialogs.BrowseAsync( this, libraries, project ) ).RunAsync( work.Token );
        var message = await result;
        if ( !_closed )
        {
            // The library answered or did not while it was read, also when nothing was chosen.
            ShowZoteroState();
        }
        if ( message is null )
            return;
        UpdateContentCommands();
        GlobalStatus.Text = message;
        return;

        EditingSession? Current() => work.IsCurrent && !_closed ? Session : null;
    } );
}
