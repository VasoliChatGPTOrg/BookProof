namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// Gives the list of differences a menu of the ribbon's own review commands. The list itself selects a right-clicked
    /// difference unless it is already part of the selection, so a batch keeps its selected differences.
    /// </summary>
    private void AttachChangeMenu() => _navigation.Changes.Results.ContextMenu = RibbonRenderer.CommandMenu( ChangeMenu.Commands( UiText.Lookup ), () => _closed );
}
