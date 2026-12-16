namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// The review decisions offered on a right-clicked difference, in the order of the Review ribbon group. The batch acts
    /// on several differences, so it stands apart from the decisions on one.
    /// </summary>
    private static ( string Id, string Header )?[] ChangeMenuCommands() =>
    [
        ( "accept", UiText.RibbonConfirmChange ),
        ( "restore", ReviewText.RestoreOriginal ),
        ( "focus-correction", UiText.RibbonEditManually ),
        ( "skip-change", UiText.RibbonSkipChange ),
        ( "mark-unresolved", UiText.RibbonMarkUnresolved ),
        null,
        ( "batch-selected", UiText.RibbonSelectedChanges )
    ];

    /// <summary>
    /// Gives the list of differences a menu of the ribbon's own review commands. The list itself selects a right-clicked
    /// difference unless it is already part of the selection, so a batch keeps its selected differences.
    /// </summary>
    private void AttachChangeMenu() => _navigation.Changes.Results.ContextMenu = CommandMenu( ChangeMenuCommands() );

    /// <summary>
    /// A context menu of registered commands for the target a list has selected; an empty entry separates groups. Each item
    /// runs its command and reads the command's availability, with the reason as its tooltip, when the menu is requested.
    /// </summary>
    private ContextMenu CommandMenu( IEnumerable<( string Id, string Header )?> entries )
    {
        var menu = new ContextMenu();
        foreach ( var entry in entries )
        {
            if ( entry is not var ( id, header ) )
            {
                menu.Items.Add( new Separator() );
                continue;
            }

            var item = new MenuItem
            {
                Header = header,
                Tag = id
            };
            item.Click += ( _, _ ) =>
            {
                if ( !_closed )
                {
                    StartCommand( id );
                }
            };
            menu.Items.Add( item );
        }

        menu.Opening += ( _, _ ) =>
        {
            foreach ( var item in menu.Items.OfType<MenuItem>() )
            {
                ToolTip.SetTip( item, RibbonRenderer.ReadAvailability( item ) );
            }
        };
        return menu;
    }
}
