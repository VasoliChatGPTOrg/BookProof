using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private EpubStructureSession? StructureSession => SessionParticipants?.Find<EpubStructureSession>();

    private static ImmutableArray<string> SelectedFileCommands { get; } = [ .. EpubFileCommands.Files.Concat( EpubFileCommands.Insert ).Select( command => command.Id ) ];

    /// <summary>The commands of the Home, Structure, Workspace and Compare pages whose buttons follow the open project or never run (#709).</summary>
    private static ImmutableArray<string> TaskPageCommands { get; } =
    [
        .. SelectedFileCommands,
        .. new[]
        {
            ContentsCommands.Editing, ContentsCommands.Generation, ContentsCommands.Pages, ContentsCommands.Structure
        }.SelectMany( group => group ).Select( command => command.Id ),
        .. WorkspaceManagementMenu.Layouts.Select( command => command.Id ),
        .. LayoutCommands.Editing.Concat( LayoutCommands.Comparison ).Select( command => command.Id ),
        .. KeptSearchCommands.Definitions.Select( command => command.Id ),
        .. AssistantCommands.Definitions.Select( command => command.Id )
    ];

    private void RegisterFileStructureCommands()
    {
        EpubFileCommands commands = new( () => StructureSession, SelectedRevisionFile, UiText.Lookup );
        commands.Register( _commandRouter, StructureEditor.ChangeFileAsync, FindSelectedFileReferencesAsync, StructureEditor.InsertSectionBreakAsync, StructureEditor.MoveSelectedBlocksAsync, ContentEditingUnavailable );
        // The buttons of the Structure page act on the file that is selected in Book.
        _navigation.Tree.SelectionChanged += ( _, _ ) => UpdateCommandAvailability( SelectedFileCommands );
    }

    /// <summary>The revision file selected in Book, or the document of a selected heading.</summary>
    private string? SelectedRevisionFile() => ( _navigation.Tree.SelectedItem as TreeViewItem )?.Tag switch
    {
        DocumentLocation { Side: BookSide.Revision } location => location.Path,
        ExplorerResource { Side: BookSide.Revision } resource => resource.Path,
        ExplorerHeading { Location.Side: BookSide.Revision } heading => heading.Location.Path,
        _ => null
    };

    /// <summary>
    /// Lists where the Revision's sources name the selected file: Find searches the raw source of the whole Revision for
    /// the file name, which is how links, images and stylesheets refer to it. Nothing in the book changes.
    /// </summary>
    private async Task FindSelectedFileReferencesAsync( string path )
    {
        var name = Path.GetFileName( path );
        if ( await FindController.ListReferencesAsync( name, FocusFindAsync ) is { } count )
        {
            GlobalStatus.Text = UiText.Format( UiText.FileReferencesListed, name, count );
        }
    }
}
