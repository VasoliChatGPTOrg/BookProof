using System.Text.RegularExpressions;
using System.Xml.Linq;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class NavigationChecks
{
    [ GeneratedRegex( "<(b|strong|span)[^>]*>Plai" ) ]
    private static partial Regex BoldPlainText();

    // Issue #367: the Design text menu offers the ribbon's own commands for the clicked target, including table actions
    // only inside a table. Issue #440 ("ribbon/context-menu placement"): looking the clicked word up is one of them.
    [ AvaloniaFact( DisplayName = "The Design text menu offers the ribbon's own commands for the clicked target and hides table actions outside a table" ) ]
    public void DesignTextContextMenu()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>T</title></head><body><p id='plain'>Plain text</p>"
            + "<table><tr><td><p id='cell'>Cell text</p></td></tr></table>"
            + "<p id='linked'><a href='#plain'>Linked text</a></p><p id='call'><a role='doc-noteref' href='#note'>Note reference</a></p>"
            + "<aside role='doc-footnote' id='note'><p>Note text</p></aside></body></html>";
        var studio = OpenRevisionSource( source );
        Execute( studio, "view-design" );
        Settle( studio );

        // A paragraph offers text, paragraph, style, language, link, note and source commands under the ribbon's own names.
        var plain = MenuAt( "plain" );
        string[] general = [ "bold", "italic", "underline", "clear-formatting", "element-language", "dictionary-lookup", "insert-link", "insert-footnote", "view-code" ];
        Assert.True( general.All( command => Entry( plain, command ) is { IsVisible: true, IsEnabled: true } item && Equals( item.Header, Title( command ) ) ), "A general command is missing, disabled or renamed in the paragraph's menu" );
        Assert.True( Entry( plain, "bold" ).InputGesture is { } gesture && gesture.Key == StudioCommandCatalog.Definitions.Single( definition => definition.Id == "bold" ).Shortcut!.Key, "Bold does not show the ribbon's shortcut" );
        Assert.True( Group( plain, ControlsText.Paragraph ).IsVisible && Entry( Group( plain, ControlsText.Paragraph ), "paragraph-properties" ).IsEnabled && Group( plain, FormattingText.Styles ).IsVisible
            && Entry( Group( plain, FormattingText.Styles ), "update-style-from-selection" ).IsVisible,
            "The paragraph and style groups are missing" );

        // Table, image, proofing and review actions have no target in a plain paragraph, so they and their dividers are absent.
        foreach ( var caption in new[]
        {
            RibbonText.Table, RibbonText.Image, RibbonText.Footnote, RibbonText.Proofing, ControlsText.Review
        } )
        {
            var group = Group( plain, caption );
            var divider = plain.Items[ plain.Items.IndexOf( group ) - 1 ] as Separator;
            Assert.True( !group.IsVisible && divider is { IsVisible: false }, caption + " is offered in a plain paragraph" );
        }

        Assert.False( Entry( plain, "open-link-target" ).IsVisible );
        Assert.Contains( Group( plain, RibbonText.Image ).Items.OfType<MenuItem>(), item => Equals( item.Tag, "image-remove" ) );

        // The command runs on the clicked paragraph as one undoable edit.
        Entry( plain, "bold" ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        PumpCommand( studio );
        Settle( studio );
        var draft = studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft;
        Assert.True( draft != source && draft.Contains( "Cell text", StringComparison.Ordinal ) && BoldPlainText().IsMatch( draft ), "Bold from the menu did not format the selected text: " + studio.GlobalStatus.Text );
        Execute( studio, "undo" );
        Settle( studio );

        // #709. A note reference is also a link. Plain hyperlinks must not offer destructive note actions.
        var linked = MenuAt( "linked" );
        Assert.True( Entry( linked, "open-link-target" ) is { IsVisible: true, IsEnabled: true } );
        Assert.True( Entry( linked, "remove-link" ) is { IsVisible: true, IsEnabled: true } );
        Assert.False( Group( linked, RibbonText.Footnote ).IsVisible );
        var reference = MenuAt( "call" );
        var note = Group( reference, RibbonText.Footnote );
        Assert.True( note.IsVisible && Entry( note, "footnote-go-reference" ).IsEnabled );
        Assert.True( Entry( reference, "open-link-target" ).IsVisible );
        Assert.Equal( Title( "footnote-remove" ), Entry( note, "footnote-remove" ).Header as string );

        // Inside a table cell the table actions appear and act on that table. #748 adds Properties, which opens the dialog of the selected table, to the eleven.
        var cell = MenuAt( "cell" );
        var table = Group( cell, RibbonText.Table );
        Assert.True( table.IsVisible && table.Items.OfType<MenuItem>().Count() == 12 && Entry( table, "table-row-below" ).IsEnabled && !Group( cell, RibbonText.Image ).IsVisible,
            "The table actions are missing inside a table cell" );
        Assert.True( Entry( table, "table-header-row" ).IsEnabled && Entry( table, "table-delete" ).IsEnabled );
        Entry( table, "table-row-below" ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        PumpCommand( studio );
        Settle( studio );
        var rows = XDocument.Parse( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft ).Descendants().Count( element => element.Name.LocalName == "tr" );
        Assert.True( rows == 2, "Row below from the menu did not add a row to the clicked table: " + studio.GlobalStatus.Text );
        studio.CloseTestSession();
        return;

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
    }

    [ AvaloniaFact( DisplayName = "Dragging a tool panel shades the edge or tab group it would dock into, names it, and a release docks there without changing a draft" ) ]
    public void DockDropPreview()
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "current-html", "view-code" );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        editor.Text += "<!-- kept while docking -->";
        var draft = editor.Text;
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var dock = studio.ToolDock!;
        var root = dock.CoordinateRoot;
        var size = root.Bounds.Size;

        // The bounds of a preview are the visible tab group, or the edge a drop there opens.
        var strip = new Rect( 10, 20, 200, 300 );
        Assert.True( DockDropTargets.PreviewBounds( DockRegion.Left, new( 1000, 500 ), [ ( DockRegion.Left, strip ) ] ) == strip
            && DockDropTargets.PreviewBounds( DockRegion.Left, new( 1000, 500 ), [] ) == new Rect( 0, 0, 200, 500 )
            && DockDropTargets.PreviewBounds( DockRegion.Bottom, new( 1000, 500 ), [] ) is { Y: 400, Width: 1000 }
            && DockDropTargets.PreviewBounds( DockRegion.Right, new( 1000, 500 ), [] ) is { X: 700, Height: 500 },
            "The preview bounds are not the visible group or the opened edge" );

        var tab = studio.GetVisualDescendants().OfType<TabItem>().First( item => item.Tag is string id && dock.PaneIds.Contains( id ) && item.IsEffectivelyVisible && dock.RegionFor( id ) != DockRegion.Left );
        var pane = ( string ) tab.Tag!;
        var handle = tab.GetVisualDescendants().OfType<TextBlock>().First();
        var from = handle.TranslatePoint( new( handle.Bounds.Width / 2, handle.Bounds.Height / 2 ), studio )!.Value;
        Assert.True( dock.DropPreviewBounds is null && dock.DropPreviewRegion is null, "A drop preview is shown before any drag" );
        Assert.True( ToolTip.GetTip( tab ) is string { Length: > 0 } && tab.ContextMenu is { Items.Count: > 0 }, "A docked panel tab does not say how to move it or lacks its menu" );

        studio.MouseDown( from, MouseButton.Left );
        studio.MouseMove( InWindow( 12, size.Height / 2 ) );
        Dispatcher.UIThread.RunJobs();
        Assert.True( dock is { DropPreviewRegion: DockRegion.Left, DropPreviewBounds: { Width: > 0 } left } && left.Right < size.Width / 2,
            "Dragging to the left edge does not shade the left dock: " + dock.DropPreviewRegion + " " + dock.DropPreviewBounds );
        var preview = studio.GetVisualDescendants().OfType<Border>().Single( border => border.Classes.Contains( "studio-dock-drop-preview" ) );
        Assert.True( preview is { IsVisible: true, IsHitTestVisible: false } && ( ( TextBlock ) preview.Child! ).Text == ShellText.DockLeft, "The preview is not a named, click-through shade" );

        studio.MouseMove( InWindow( size.Width / 2, size.Height - 6 ) );
        Dispatcher.UIThread.RunJobs();
        Assert.True( dock.DropPreviewRegion == DockRegion.Bottom && ( ( TextBlock ) preview.Child! ).Text == ShellText.DockBottom, "Moving to the bottom edge does not move the preview" );

        studio.MouseMove( InWindow( 12, size.Height / 2 ) );
        studio.MouseUp( InWindow( 12, size.Height / 2 ), MouseButton.Left );
        Dispatcher.UIThread.RunJobs();
        Settle( studio );
        Assert.True( dock.RegionFor( pane ) == DockRegion.Left && !dock.IsHidden( pane ) && dock.DropPreviewBounds is null && !preview.IsVisible, "The release did not dock the panel where the preview was or left the preview" );
        Assert.True( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ), "Docking by drag changed the draft or replaced its editor" );
        studio.CloseTestSession();
        return;

        Point InWindow( double x, double y ) => root.TranslatePoint( new( x, y ), studio )!.Value;
    }

    [ AvaloniaFact( DisplayName = "The Inspector marks each paragraph value as inherited, declared by a rule or set locally and names the source without changing the document" ) ]
    public void InspectorValueSources()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>T</title><style>body { font-family: serif; } p.lead { text-align: center; }</style></head>"
            + "<body><p id='lead' class='lead' style='margin-top: 2em'>Lead text</p><p id='other'>Other text</p></body></html>";
        var studio = OpenRevisionSource( source );
        Execute( studio, "view-design" );
        Settle( studio );
        SelectDesignText( studio, "lead", 0, 4 );
        Settle( studio );

        var font = Value( "StudioParagraphFont" );
        var alignment = Value( "StudioParagraphAlignment" );
        var before = Value( "StudioParagraphSpaceBefore" );
        Assert.True( font.Classes.Contains( "studio-property-inherited" ) && ( ( string ) ToolTip.GetTip( font )! ).Contains( "body", StringComparison.Ordinal ), "An inherited font is not marked with its ancestor: " + ToolTip.GetTip( font ) );
        Assert.True( !alignment.Classes.Contains( "studio-property-inherited" ) && !alignment.Classes.Contains( "studio-property-local" ) && ( ( string ) ToolTip.GetTip( alignment )! ).Contains( "p.lead", StringComparison.Ordinal )
            && ( ( string ) ToolTip.GetTip( alignment )! ).Contains( "book.xhtml", StringComparison.Ordinal ),
            "A declared alignment does not name its rule and resource: " + ToolTip.GetTip( alignment ) );
        Assert.True( before.Classes.Contains( "studio-property-local" ) && ( ( string ) ToolTip.GetTip( before )! ).Contains( "2em", StringComparison.Ordinal ), "A style attribute is not marked as a local override: " + ToolTip.GetTip( before ) );

        // Another paragraph has no local override or rule of its own, and several paragraphs only report mixed values.
        SelectDesignText( studio, "other", 0, 4 );
        Settle( studio );
        Assert.True( !before.Classes.Contains( "studio-property-local" ) && !alignment.Classes.Contains( "studio-property-local" ) && font.Classes.Contains( "studio-property-inherited" ), "A mark of the previous paragraph stayed on the next one" );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source && studio.Session.Buffers.All( buffer => !buffer.Modified ), "Inspecting changed the document" );
        studio.CloseTestSession();
        return;
        TextBlock Value( string name ) => Find<TextBlock>( studio, name );
    }
}
