using static BookProof.Core.WorkspaceDockingState;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal CommandPaletteWindow? ActiveCommandPalette { get; private set; }

    internal IReadOnlyList<CommandMatch> SearchCommandsFor( string query )
    {
        var extra = ToolDockCommandDefinitions();
        if ( Session.Project.After is { } book )
        {
            extra = extra.Concat( BookStyles.Catalog( book ).Select( style => new CommandDefinition( SelectStylePrefix + style.Id, UiText.Format( UiText.ApplyNamedStyleCommand, BookStyles.DisplayName( style ) ), UiText.Styles ) ) );
        }

        if ( Session.Project.After is { } revision )
        {
            extra = extra.Concat( BookStyles.Catalog( revision ).Select( style => new CommandDefinition( UpdateStylePrefix + style.Id,
                UiText.Format( UiText.UpdateStyleToMatchSelection, BookStyles.DisplayName( style ) ), UiText.Styles ) ) );
        }

        return _commandRouter.Search( query, extra );
    }

    private string? CommandUnavailable( string id ) => _commandRouter.Unavailable( id );

    /// <summary>Shows why an action cannot run now and reports whether it was refused.</summary>
    private bool Refused( string? reason )
    {
        if ( reason is not null )
        {
            GlobalStatus.Text = reason;
        }

        return reason is not null;
    }

    private bool CommandRefused( string id ) => Refused( CommandUnavailable( id ) );

    private void AttachCommandSearch()
    {
        AddHandler( KeyDownEvent,
            async ( _, e ) =>
        {
            if ( CommandRouter.Shortcut( e ) != "command-search" )
                return;
            e.Handled = true;
            await ExecuteAsync( "command-search" );
        },
            Avalonia.Interactivity.RoutingStrategies.Tunnel,
            true );
    }

    private async Task ShowCommandSearchAsync()
    {
        if ( _executing || ActiveCommandPalette is not null )
            return;
        string? command;
        try
        {
            ActiveCommandPalette = new CommandPaletteWindow( SearchCommandsFor );
            command = await ActiveCommandPalette.ShowDialog<string?>( this );
        }
        finally
        {
            ActiveCommandPalette = null;
        }
        if ( command is null || _closed )
            return;
        var reason = CommandUnavailable( command );
        if ( reason is not null )
        {
            GlobalStatus.Text = reason;
            return;
        }
        await ExecuteAsync( command );
        if ( ( command is "view-code" or "view-split" ) && State.ActivePath is { } path && Views[ State.ActiveSide ].Editors.TryGetValue( path, out var editor ) )
        {
            editor.TextArea.Focus();
        }
    }

    private async Task FocusToolAsync( string pane )
    {
        if ( ToolDock is null || !KnownPane( pane ) )
            return;
        if ( pane == CorrectionPane && State.Mode != WorkMode.Compare )
        {
            SetWorkMode( WorkMode.Compare );
            await RefreshLiveAsync();
        }
        SelectToolPane( pane );
        if ( pane == FindPane )
        {
            EnsureFindPaneSpace();
            _findPanel.FocusQuery();
        }
        if ( pane == PdfAlignmentPane )
        {
            EnsurePdfAlignmentSpace();
        }

        GlobalStatus.Text = UiText.Format( UiText.Opened, pane );
    }
}
