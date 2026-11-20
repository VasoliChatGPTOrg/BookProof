namespace BookProof.App;

public sealed partial class StudioWindow
{
    private static readonly ImmutableArray<string> ListCommandIds = [ "list", "ordered-list", "indent-list", "outdent-list" ];

    private Control ListEditingControls() => Row(
        IconCommand( "list", UiText.BulletedList, "list" ),
        IconCommand( "ordered-list", UiText.NumberedList, "ordered-list" ),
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
        await TransformContentAsync( ( source, anchor, active, ct ) => SourceLists.Apply( source, anchor, active, edit, ct ), UiText.ListStructureUpdatedDraft );
    }

    private void RegisterListCommands() => _commandRouter.Register( ListCommandIds.ToArray(), EditListAsync, _ => ContentEditingUnavailable() );
}
