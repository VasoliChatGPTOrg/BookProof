internal sealed partial class GuiSuite
{
    private void DesignTextContextMenu() => Test( "The Design text menu offers the ribbon's own commands for the clicked target and hides table actions outside a table",
        () =>
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>T</title></head><body><p id='plain'>Plain text</p><table><tr><td><p id='cell'>Cell text</p></td></tr></table></body></html>";
        var studio = OpenRevisionSource( source );
        Execute( studio, "view-design" );
        Settle( studio );
        ContextMenu MenuAt( string id )
        {
            var paragraph = SelectDesignText( studio, id, 0, 4 );
            Settle( studio );
            var menu = paragraph.Editor.ContextMenu!;
            ( ( Action ) menu.Tag! )();
            return menu;
        }

        MenuItem Entry( ItemsControl owner, string command ) => owner.Items.OfType<MenuItem>().Single( item => Equals( item.Tag, command ) );
        MenuItem Group( ContextMenu menu, string caption ) => menu.Items.OfType<MenuItem>().Single( item => Equals( item.Header, caption ) );
        string Title( string command ) => StudioCommandCatalog.Definitions.Single( definition => definition.Id == command ).Title;

        // A paragraph offers text, paragraph, style, language, link, note and source commands under the ribbon's own names.
        var plain = MenuAt( "plain" );
        string[] general = [ "bold", "italic", "underline", "clear-formatting", "element-language", "insert-link", "insert-footnote", "view-code" ];
        Check( general.All( command => Entry( plain, command ) is { IsVisible: true, IsEnabled: true } item && Equals( item.Header, Title( command ) ) ), "A general command is missing, disabled or renamed in the paragraph's menu" );
        Check( Entry( plain, "bold" ).InputGesture is { } gesture && gesture.Key == StudioCommandCatalog.Definitions.Single( definition => definition.Id == "bold" ).Shortcut!.Key, "Bold does not show the ribbon's shortcut" );
        Check( Group( plain, UiText.Paragraph ).IsVisible && Entry( Group( plain, UiText.Paragraph ), "paragraph-properties" ).IsEnabled && Group( plain, UiText.Styles ).IsVisible
            && Entry( Group( plain, UiText.Styles ), "update-style-from-selection" ) is not null,
            "The paragraph and style groups are missing" );

        // Table, image, proofing and review actions have no target in a plain paragraph, so they and their dividers are absent.
        foreach ( var caption in new[]
        {
            UiText.Table, UiText.Image, UiText.Proofing, UiText.Review
        } )
        {
            var group = Group( plain, caption );
            var divider = plain.Items[ plain.Items.IndexOf( group ) - 1 ] as Separator;
            Check( !group.IsVisible && divider is { IsVisible: false }, caption + " is offered in a plain paragraph" );
        }

        Check( !Entry( plain, "footnote-remove" ).IsVisible, "Remove footnote is offered without a note" );

        // The command runs on the clicked paragraph as one undoable edit.
        Entry( plain, "bold" ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        Pump( studio.CommandTask );
        Settle( studio );
        var draft = studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft;
        Check( draft != source && draft.Contains( "Cell text", StringComparison.Ordinal ) && System.Text.RegularExpressions.Regex.IsMatch( draft, "<(b|strong|span)[^>]*>Plai" ), "Bold from the menu did not format the selected text: " + studio.GlobalStatus.Text );
        Execute( studio, "undo" );
        Settle( studio );

        // Inside a table cell the table actions appear and act on that table.
        var cell = MenuAt( "cell" );
        var table = Group( cell, UiText.Table );
        Check( table.IsVisible && table.Items.OfType<MenuItem>().Count() == 9 && Entry( table, "table-row-below" ).IsEnabled && !Group( cell, UiText.Image ).IsVisible,
            "The table actions are missing inside a table cell" );
        Entry( table, "table-row-below" ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        Pump( studio.CommandTask );
        Settle( studio );
        var rows = System.Xml.Linq.XDocument.Parse( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft ).Descendants().Count( element => element.Name.LocalName == "tr" );
        Check( rows == 2, "Row below from the menu did not add a row to the clicked table: " + studio.GlobalStatus.Text );
        studio.CloseTestSession();
    } );
}
