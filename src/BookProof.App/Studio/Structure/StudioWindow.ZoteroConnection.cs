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
            () => UpdateContentCommands(),
            message => GlobalStatus.Text = message ),
        OperatingSystem.IsBrowser() );

    internal ZoteroWebConnection ZoteroWeb => _runtime.ReferenceProviders.Web;

    partial void RegisterZoteroCommands()
    {
        ZoteroWorkflow.Register( _commandRouter.Register, RevisionUnavailable, BrowseZoteroLibraryAsync );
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
    /// step. Records already there are kept; one whose metadata differs from the project's snapshot is left for Refresh.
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
}
