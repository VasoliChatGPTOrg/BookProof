using System.Xml.Linq;
using Avalonia.Automation;

namespace Vipl.BookProof.App.Tests;

public sealed partial class EditingChecks
{
    // #646 and 13333ff3: IDs contributed by the operation table must reach the selected cell, not the adjacent action.
    [ AvaloniaFact( DisplayName = "Table commands insert before the selected row and column and toggle its header in Code" ) ]
    public void TableCommandsInsertBeforeSelectedRow()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Table</title></head><body>"
            + "<table><tr><td>Anchor cell</td><td>Neighbour</td></tr></table></body></html>";
        var studio = OpenRevisionSource( source );
        foreach ( var id in new[] { "table-row-above", "table-column-before", "table-header-row" } )
        {
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Anchor cell", 2 );
            Execute( studio, id );
        }
        var buffer = ModifiedValidDraft( studio, "book.xhtml" );
        var rows = XDocument.Parse( buffer.Draft ).Descendants().Where( element => element.Name.LocalName == "tr" ).ToArray();
        Assert.True( rows.Length == 2 && !rows[ 0 ].Value.Contains( "Anchor cell", StringComparison.Ordinal ) );
        var cells = rows[ 1 ].Elements().ToArray();
        Assert.True( cells is [ _, { Value: "Anchor cell" }, { Value: "Neighbour" } ] );
        Assert.True( cells.All( cell => cell.Name.LocalName == "th" && cell.Attribute( "scope" )?.Value == "col" ) );
        Execute( studio, "undo" );
        Assert.True( XDocument.Parse( buffer.Draft ).Descendants().All( element => element.Name.LocalName != "th" ) );
    }

    [ AvaloniaFact( DisplayName = "Delete Table confirms removal of the selected table and restores it on Undo" ) ]
    public void DeleteTableConfirmsRemovalOfSelectedTable()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Tables</title></head><body>"
            + "<table><tr><td>Remove this cell</td></tr></table><table><tr><td>Keep adjacent table</td></tr></table></body></html>";
        CheckContentRemovalConfirmation( source, "Remove this cell", "table-delete", "StudioDeleteTableDialog", RichContentText.RibbonDeleteTable, "Keep adjacent table" );
    }

    // Introduced by 13333ff3 "Edit semantic table rows columns headers and captions" (no issue cited): table commands
    // protect the Original, invalid drafts and profile restrictions and discard changed dialog contexts.
    [ AvaloniaFact( DisplayName = "Table commands protect Original invalid drafts and profile restrictions and discard changed dialog contexts" ) ]
    public void TableCommandsProtectOriginalInvalidDrafts()
    {
        var ( studio, original, baseline ) = OpenLinkOriginal();
        studio.DialogAnswers.Table = ( _, _ ) => throw new CheckFailedException( "A protected source must not open the table editor" );
        var ( code, buffer, before, profile ) = RefuseOriginalAndInvalidDraft( studio, new( "insert-table", NoElementsAllowed, AlphaOffset: 1, Focus: false ) );
        studio.DialogAnswers.Table = ( _, _ ) => Task.FromResult<TableEdit?>( new( TableOperation.Insert ) );
        RestrictedCommandKeepsDraft( studio, "insert-table", buffer, before, profile );
        var held = new HeldAnswer<TableEdit>();
        studio.DialogAnswers.Table = ( _, _ ) => held.Ask();
        var editing = held.Show( studio, "insert-table" );
        code.Text = before + "<!-- newer source -->";
        var newer = code.Text;
        held.Close( new( TableOperation.Insert ) );
        Pump( editing );
        Assert.True( buffer.Draft == newer && studio.GlobalStatus.Text == RichContentText.TableEditContextChanged );
        Assert.True( Preserved( original, baseline ) );
    }

    [ AvaloniaFact( DisplayName = "The native table dialog exposes accessible dimensions caption and operation choices and rejects invalid creation sizes" ) ]
    public void TableDialogRejectsInvalidSizes()
    {
        var studio = OpenStudio( "edit" );
        var dialog = TrackView( new SourceTableDialog( new( false, 0, 0, 0, 0, "" ), TableOperation.Insert ) );
        var editing = dialog.ShowDialog<TableEdit?>( studio );
        Dispatcher.UIThread.RunJobs();
        var rows = dialog.FindControl<TextBox>( "TableRows" )!;
        var columns = dialog.FindControl<TextBox>( "TableColumns" )!;
        var apply = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, ControlsText.ApplyToDrafts ) );
        rows.Text = "0";
        apply.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Assert.True( dialog.IsVisible && AutomationProperties.GetName( rows ) == RichContentText.TableRows );
        Assert.True( AutomationProperties.GetName( dialog.FindControl<ComboBox>( "TableOperation" )! ) == RichContentText.TableOperation );
        Assert.True( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.SourceTableDialog.Width" )! );
        rows.Text = "2";
        columns.Text = "3";
        dialog.FindControl<TextBox>( "TableCaption" )!.Text = "Caption & identity";
        apply.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( editing );
        Assert.True( editing.GetAwaiter().GetResult() is { Operation: TableOperation.Insert, Rows: 2, Columns: 3, Caption: "Caption & identity", HeaderRow: true } );
    }

    [ AvaloniaFact( DisplayName = "The Inspector offers table actions only while the selection is inside a table" ) ]
    public void InspectorTableActions()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>T</title></head><body><p>Plain text</p><table><tr><td>Cell text</td></tr></table></body></html>";
        var studio = OpenRevisionSource( source );
        var actions = Find<StackPanel>( studio, "StudioInspectorTableActions" );
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Plain text", 2 );
        Settle( studio );
        Assert.False( actions.IsVisible, "Table actions are offered outside a table" );
        // #646 and #471 (3b1c0de4). The palette must agree with the Inspector even after a stale search result is invoked.
        Assert.True( studio.CommandUnavailable( "insert-table" ) is null );
        var existing = TableCommands.Actions.Where( action => action.Operation != TableOperation.Insert ).ToArray();
        Assert.True( existing.Length == 11 && existing.All( action => studio.CommandUnavailable( action.Id ) == ControlsText.SelectMatchingDocumentObject ) );
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Cell text", 2 );
        Settle( studio );
        Assert.True( actions.IsVisible && actions.Children.OfType<Button>().All( action => action.IsEnabled ), "Table actions are missing inside a table: " + studio.GlobalStatus.Text );
        Assert.True( existing.All( action => studio.CommandUnavailable( action.Id ) is null ) );
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Plain text", 2 );
        Settle( studio );
        var version = studio.Session.ChangeVersion;
        Pump( studio.ExecuteAsync( "table-row-below" ) );
        Assert.True( studio.GlobalStatus.Text == ControlsText.SelectMatchingDocumentObject && studio.Session.ChangeVersion == version );
        Assert.True( !actions.IsVisible && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source, "Leaving the table kept its actions or changed the document" );
    }

    [ AvaloniaFact( DisplayName = "Insert Caption edits a table caption in place and inserts a figure caption with Cancel and Undo" ) ]
    public void CheckInsertCaption()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Captions</title></head><body>"
            + "<table id='table'><caption id='label'><a href='#table'>Old title</a></caption><tr><td>Cell text</td></tr></table>"
            + "<figure id='figure'><p>Figure text</p></figure></body></html>";
        var studio = OpenRevisionSource( source );
        foreach ( var ( marker, name, initial ) in new[]
        {
            ( "Cell text", HtmlTags.Caption, "Old title" ), ( "Figure text", HtmlTags.FigureCaption, "" )
        } )
        {
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", marker, 2 );
            var ( cancelled, pending ) = OpenViewDialog<CaptionDialog>( studio, "insert-caption" );
            InvokeTextDialogButton( cancelled, ControlsText.Cancel, pending );
            Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );

            var ( dialog, command ) = OpenViewDialog<CaptionDialog>( studio, "insert-caption" );
            var input = Find<TextBox>( dialog, "CaptionText" );
            Assert.True( input.Text == initial );
            input.Text = "Updated title";
            InvokeTextDialogButton( dialog, ControlsText.Apply, command );
            var after = XDocument.Parse( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) );
            var caption = after.Descendants().Single( element => element.Name.LocalName == name );
            Assert.True( caption.Value == "Updated title" && caption == caption.Parent!.Elements().First() );
            if ( name == HtmlTags.Caption )
            {
                Assert.True( caption.Attribute( "id" )?.Value == "label" && caption.Elements().Single().Attribute( "href" )?.Value == "#table" );
            }
            UndoRestoresChapter( studio, source );
        }
    }

    // #646: table actions are shared by the dialog and catalog. Opening either in a second language must not
    // reuse the titles captured by the first one. The operation and ID pair stays fixed across languages.
    [ AvaloniaFact( DisplayName = "Table actions and catalog titles follow the active interface language" ) ]
    public void TableCommandLanguages()
    {
        InEachLanguage( [ "en", "sr-Latn", "sr-Cyrl" ],
            _ =>
        {
            CheckAction( "table-row-above", TableOperation.RowAbove, RichContentText.AddTableRowAbove );
            CheckAction( "table-column-before", TableOperation.ColumnBefore, RichContentText.AddTableColumnBefore );
            CheckAction( "table-header-row", TableOperation.HeaderRow, RichContentText.ToggleTableHeaderRow );
        } );
        return;

        static void CheckAction( string id, TableOperation operation, string caption )
        {
            var action = TableCommands.Actions.Single( candidate => candidate.Id == id );
            var command = StudioCommandCatalog.Definitions.Single( candidate => candidate.Id == id );
            Assert.True( action.Operation == operation && action.Title == caption && command.Title == caption && command.Category == RibbonText.Table,
                "An earlier interface language leaked into the table dialog or its catalog" );
        }
    }

    // #753. Exercise both editor surfaces on Windows and capture the changed object.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaTheory( DisplayName = "Semantic tables with rows columns headers and captions are created and edited and shared Undo and Original bytes are retained" ) ]
    [ InlineData( "view-code" ), InlineData( "view-design" ) ]
    public void CheckTableWorkflow( string mode )
    {
        var ( studio, original, baseline ) = OpenLinkBooks();
        PlaceLinkBookCaret( studio, mode, 1 );
        var inserting = new AskedDialog<SourceTableTarget>();
        studio.DialogAnswers.Table = ( target, _ ) => inserting.Answer( target, new TableEdit( TableOperation.Insert, 2, 2, "Data" ) );
        Execute( studio, "insert-table" );
        Assert.False( inserting.Request.Existing );
        var buffer = ModifiedValidDraft( studio, "book.xhtml" );
        var xml = XDocument.Parse( buffer.Draft );
        Assert.Equal( 2, xml.Descendants().Count( element => element.Name.LocalName == "th" ) );
        Execute( studio, "table-row-below", "table-column-after", "table-header-column" );
        xml = XDocument.Parse( buffer.Draft );
        Assert.Equal( 3, xml.Descendants().Count( element => element.Name.LocalName == "tr" ) );
        Assert.Equal( 3, xml.Descendants().Count( element => element.Attribute( "scope" )?.Value == "row" ) );
        Execute( studio, "table-delete-column", "table-delete-row" );
        var editing = new AskedDialog<( SourceTableTarget Target, TableOperation Initial )>();
        studio.DialogAnswers.Table = ( target, initial ) => editing.Answer( ( target, initial ), new TableEdit( TableOperation.Caption, Caption: "Updated data" ) );
        Execute( studio, "table-caption" );
        Assert.True( editing.Request is { Target: { Existing: true, Rows: 2, Columns: 2 }, Initial: TableOperation.Caption } );
        ( var updated, xml ) = ParsedDraft( buffer );
        Assert.Equal( "Updated data", xml.Descendants( XName.Get( HtmlTags.Caption, XmlNamespaces.Xhtml ) ).Single().Value );
        Assert.True( KeepsEmphasisAndOldLink( xml ) );
        Execute( studio, "undo" );
        Assert.True( buffer.Draft != updated );
        Execute( studio, "redo" );
        Assert.True( buffer.Draft == updated && Preserved( original, baseline ) );
        Execute( studio, "apply-drafts", "view-design" );
        var grid = studio.Views[ BookSide.Revision ].DesignFlow!.GetVisualDescendants().OfType<Grid>().Single( control => control.Classes.Contains( "studio-design-table" ) );
        Assert.True( grid.RowDefinitions.Count == 2 && grid.ColumnDefinitions.Count == 2 && grid.Children.Count == 4 );
        SaveLaidOutCapture( studio, $"win19-753-table-{mode}.png" );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == updated && !buffer.Modified );
    }
}
