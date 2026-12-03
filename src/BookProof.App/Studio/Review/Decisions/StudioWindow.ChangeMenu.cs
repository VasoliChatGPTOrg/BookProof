namespace BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The review decisions offered on a right-clicked difference, in the order of the Review ribbon group.</summary>
    private static ( string Id, string Header )[] ChangeMenuCommands() =>
    [
        ( "accept", UiText.RibbonConfirmChange ),
        ( "restore", UiText.RestoreOriginal ),
        ( "focus-correction", UiText.RibbonEditManually ),
        ( "skip-change", UiText.RibbonSkipChange ),
        ( "mark-unresolved", UiText.RibbonMarkUnresolved ),
        ( "batch-selected", UiText.RibbonSelectedChanges )
    ];

    /// <summary>
    /// Gives the list of differences a menu of the ribbon's own review commands. The list itself selects a right-clicked
    /// difference unless it is already part of the selection, so a batch keeps its selected differences.
    /// </summary>
    private void AttachChangeMenu()
    {
        var menu = new ContextMenu();
        foreach ( var ( id, header ) in ChangeMenuCommands() )
        {
            // The batch acts on several differences; it stands apart from the decisions on one.
            if ( id == "batch-selected" )
            {
                menu.Items.Add( new Separator() );
            }

            var item = new MenuItem
            {
                Header = header,
                Tag = id
            };
            // The item runs the registered command; its state is read when the menu opens, for the differences selected then.
            item.Click += async ( _, _ ) =>
            {
                if ( !_closed )
                {
                    await ExecuteAsync( id );
                }
            };
            menu.Items.Add( item );
        }

        menu.Opening += ( _, _ ) =>
        {
            foreach ( var item in menu.Items.OfType<MenuItem>() )
            {
                ToolTip.SetTip( item, ReadAvailability( item ) );
            }
        };
        _navigation.Changes.Results.ContextMenu = menu;
    }
}
