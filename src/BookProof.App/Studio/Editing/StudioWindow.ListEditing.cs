using AngleSharp.Dom;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private static readonly ImmutableArray<string> ListCommandIds = [ "list", "ordered-list", "indent-list", "outdent-list" ];

    private StackPanel ListEditingControls() => Row(
        IconCommand( "list", UiText.BulletedList, "list", checkable: true ),
        IconCommand( "ordered-list", UiText.NumberedList, "ordered-list", checkable: true ),
        IconCommand( "indent-list", UiText.IndentListItems, "indent" ),
        IconCommand( "outdent-list", UiText.OutdentListItems, "outdent" ) );

    private async Task EditListAsync( string command )
    {
        if ( CommandRefused( command ) )
            return;
        var edit = command switch
        {
            "list" => ListEdit.Unordered,
            "ordered-list" => ListEdit.Ordered,
            "indent-list" => ListEdit.Indent,
            _ => ListEdit.Outdent
        };
        string[] added = edit switch
        {
            ListEdit.Unordered => [ HtmlTags.UnorderedList, HtmlTags.ListItem ],
            ListEdit.Ordered => [ HtmlTags.OrderedList, HtmlTags.ListItem ],
            _ => []
        };
        if ( ProfileRefusesElements( added ) )
            return;
        var input = CaptureContentSelection();
        if ( await TransformContentAsync( input, ( source, anchor, active, ct ) => SourceLists.Apply( source, anchor, active, edit, ct ),
            UiText.ListStructureUpdatedDraft ) && input.Design is not null )
        {
            HighlightDesignSelection( input.Source.Buffer, expandCaretElement: false );
        }
    }

    private void UpdateListToggleState()
    {
        var kinds = ActiveListKinds();
        ShowCommandToggle( "list", StateOf( HtmlTags.UnorderedList ) );
        ShowCommandToggle( "ordered-list", StateOf( HtmlTags.OrderedList ) );
        return;

        bool? StateOf( string tag ) => !kinds.Contains( tag ) ? false : kinds.Length == 1 ? true : null;
    }

    private string?[] ActiveListKinds()
    {
        if ( ActiveBuffer is not { Error: null } buffer || Session.BookFor( buffer.Side )?.FindDocument( buffer.Path ) is null ||
            State.ViewFor( buffer.Side, buffer.Path ).Selection is not { Anchor.BlockIndex: { } anchor, Active.BlockIndex: { } active } selection )
            return [];
        var blocks = SourceLocationModel( buffer ).Blocks;
        var start = Math.Min( anchor, active );
        var end = Math.Max( anchor, active );
        if ( end >= blocks.Count || start < 0 )
            return [];
        if ( start != end && ( selection.Direction == SelectionDirection.Backward ? selection.Anchor : selection.Active ).TextOffset == 0 )
        {
            end --;
        }
        return
        [
            .. blocks
                .Skip( start )
                .Take( end - start + 1 )
                .Select( item => item.Ancestors<IElement>()
                    .FirstOrDefault( parent => parent is { NamespaceUri: XmlNamespaces.Xhtml, LocalName: HtmlTags.OrderedList or HtmlTags.UnorderedList } )?.LocalName )
                .Distinct( StringComparer.Ordinal )
        ];
    }

    private void RegisterListCommands() => _commandRouter.Register( [ .. ListCommandIds ], EditListAsync, _ => ContentEditingUnavailable() );
}
