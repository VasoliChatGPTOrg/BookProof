using System.Globalization;
using System.Xml.Linq;
using Avalonia.Automation;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void TableEditing()
    {
        // #646 and 13333ff3: IDs contributed by the operation table must reach the selected cell, not the adjacent action.
        Test( "Table commands insert before the selected row and column and toggle its header in Code",
            () =>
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
            Check( rows.Length == 2 && !rows[ 0 ].Value.Contains( "Anchor cell", StringComparison.Ordinal ) );
            var cells = rows[ 1 ].Elements().ToArray();
            Check( cells.Length == 3 && cells[ 1 ].Value == "Anchor cell" && cells[ 2 ].Value == "Neighbour" );
            Check( cells.All( cell => cell.Name.LocalName == "th" && cell.Attribute( "scope" )?.Value == "col" ) );
            Execute( studio, "undo" );
            Check( !XDocument.Parse( buffer.Draft ).Descendants().Any( element => element.Name.LocalName == "th" ) );
            studio.CloseTestSession();
        } );
        // #646: table actions are shared by the dialog and catalog. Opening either in a second language must not
        // reuse the titles captured by the first one. The operation and ID pair stays fixed across languages.
        Test( "Table actions and catalog titles follow the active interface language", TableCommandLanguages );
        Test( "Insert Caption edits a table caption in place and inserts a figure caption with Cancel and Undo", CheckInsertCaption );
        Test( "Delete Table confirms removal of the selected table and restores it on Undo",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Tables</title></head><body>"
                + "<table><tr><td>Remove this cell</td></tr></table><table><tr><td>Keep adjacent table</td></tr></table></body></html>";
            CheckContentRemovalConfirmation( source, "Remove this cell", "table-delete", "StudioDeleteTableDialog", UiText.RibbonDeleteTable, "Keep adjacent table" );
        } );

        foreach ( var mode in new[] { "view-code", "view-design" } )
        {
            Test( $"{mode} creates semantic tables edits rows columns headers and captions and retains shared Undo and Original bytes",
                () => CheckTableWorkflow( mode ) );
        }
        // Introduced by 13333ff3 "Edit semantic table rows columns headers and captions" (no issue cited): table commands
        // protect the Original, invalid drafts and profile restrictions and discard changed dialog contexts.
        Test( "Table commands protect Original invalid drafts and profile restrictions and discard changed dialog contexts",
            () =>
        {
            var studio = OpenStudio();
            var original = LinkBook();
            var baseline = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            studio.DialogAnswers.Table = ( _, _ ) => throw new CheckFailedException( "A protected source must not open the table editor" );
            var ( code, buffer, before, profile ) = RefuseOriginalAndInvalidDraft( studio, new( "insert-table", NoElementsAllowed, AlphaOffset: 1, Focus: false ) );
            studio.DialogAnswers.Table = ( _, _ ) => Task.FromResult<TableEdit?>( new( TableOperation.Insert ) );
            Execute( studio, "insert-table" );
            Check( buffer.Draft == before );
            studio.Session.ChangeValidationProfile( profile );
            var entered = new TaskCompletionSource();
            var choice = new TaskCompletionSource<TableEdit?>();
            studio.DialogAnswers.Table = ( _, _ ) =>
            {
                entered.SetResult();
                return choice.Task;
            };
            var editing = studio.ExecuteAsync( "insert-table" );
            Pump( entered.Task );
            code.Text = before + "<!-- newer source -->";
            var newer = code.Text;
            choice.SetResult( new( TableOperation.Insert ) );
            Pump( editing );
            Check( buffer.Draft == newer && studio.GlobalStatus.Text == RichContentText.TableEditContextChanged );
            Check( Preserved( original, baseline ) );
        } );
        Test( "The native table dialog exposes accessible dimensions caption and operation choices and rejects invalid creation sizes",
            () =>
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
            Check( dialog.IsVisible && AutomationProperties.GetName( rows ) == RichContentText.TableRows );
            Check( AutomationProperties.GetName( dialog.FindControl<ComboBox>( "TableOperation" )! ) == RichContentText.TableOperation );
            Check( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.SourceTableDialog.Width" )! );
            rows.Text = "2";
            columns.Text = "3";
            dialog.FindControl<TextBox>( "TableCaption" )!.Text = "Caption & identity";
            apply.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( editing );
            Check( editing.GetAwaiter().GetResult() is { Operation: TableOperation.Insert, Rows: 2, Columns: 3, Caption: "Caption & identity", HeaderRow: true } );
        } );
    }

    private void InspectorTableActions() => Test( "The Inspector offers table actions only while the selection is inside a table",
        () =>
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>T</title></head><body><p>Plain text</p><table><tr><td>Cell text</td></tr></table></body></html>";
        var studio = OpenRevisionSource( source );
        var actions = Find<StackPanel>( studio, "StudioInspectorTableActions" );
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Plain text", 2 );
        Settle( studio );
        Check( !actions.IsVisible, "Table actions are offered outside a table" );
        // #646 and #471 (3b1c0de4). The palette must agree with the Inspector even after a stale search result is invoked.
        Check( studio.CommandUnavailable( "insert-table" ) is null );
        var existing = TableEditingCommands.Actions.Where( action => action.Operation != TableOperation.Insert ).ToArray();
        Check( existing.Length == 11 && existing.All( action => studio.CommandUnavailable( action.Id ) == UiText.SelectMatchingDocumentObject ) );
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Cell text", 2 );
        Settle( studio );
        Check( actions.IsVisible && actions.Children.OfType<Button>().All( action => action.IsEnabled ), "Table actions are missing inside a table: " + studio.GlobalStatus.Text );
        Check( existing.All( action => studio.CommandUnavailable( action.Id ) is null ) );
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Plain text", 2 );
        Settle( studio );
        var version = studio.Session.ChangeVersion;
        Pump( studio.ExecuteAsync( "table-row-below" ) );
        Check( studio.GlobalStatus.Text == UiText.SelectMatchingDocumentObject && studio.Session.ChangeVersion == version );
        Check( !actions.IsVisible && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source, "Leaving the table kept its actions or changed the document" );
        studio.CloseTestSession();
    } );

    private void CheckInsertCaption()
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
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );

            var ( dialog, command ) = OpenViewDialog<CaptionDialog>( studio, "insert-caption" );
            var input = Find<TextBox>( dialog, "CaptionText" );
            Check( input.Text == initial );
            input.Text = "Updated title";
            InvokeTextDialogButton( dialog, ControlsText.Apply, command );
            var after = XDocument.Parse( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) );
            var caption = after.Descendants().Single( element => element.Name.LocalName == name );
            Check( caption.Value == "Updated title" && caption == caption.Parent!.Elements().First() );
            if ( name == HtmlTags.Caption )
            {
                Check( caption.Attribute( "id" )?.Value == "label" && caption.Elements().Single().Attribute( "href" )?.Value == "#table" );
            }
            UndoRestoresChapter( studio, source );
        }
        studio.CloseTestSession();
    }

    private static void TableCommandLanguages()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            foreach ( var language in new[] { "en", "sr-Latn", "sr-Cyrl" } )
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
                CheckAction( "table-row-above", TableOperation.RowAbove, RichContentText.AddTableRowAbove );
                CheckAction( "table-column-before", TableOperation.ColumnBefore, RichContentText.AddTableColumnBefore );
                CheckAction( "table-header-row", TableOperation.HeaderRow, RichContentText.ToggleTableHeaderRow );
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
        return;

        static void CheckAction( string id, TableOperation operation, string caption )
        {
            var action = TableEditingCommands.Actions.Single( candidate => candidate.Id == id );
            var command = StudioCommandCatalog.Definitions.Single( candidate => candidate.Id == id );
            Check( action.Operation == operation && action.ToString() == caption && command.Title == caption && command.Category == UiText.Table,
                "An earlier interface language leaked into the table dialog or its catalog" );
        }
    }

    private void CheckTableWorkflow( string mode )
    {
        var studio = OpenStudio( "edit" );
        var original = LinkBook();
        var baseline = Snapshot( original );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
        PlaceLinkBookCaret( studio, mode, 1 );
        studio.DialogAnswers.Table = ( target, _ ) =>
        {
            Check( !target.Existing );
            return Task.FromResult<TableEdit?>( new( TableOperation.Insert, 2, 2, "Data" ) );
        };
        Execute( studio, "insert-table" );
        var buffer = ModifiedValidDraft( studio, "book.xhtml" );
        var xml = XDocument.Parse( buffer.Draft );
        Check( xml.Descendants().Count( element => element.Name.LocalName == "th" ) == 2 );
        Execute( studio, "table-row-below", "table-column-after", "table-header-column" );
        xml = XDocument.Parse( buffer.Draft );
        Check( xml.Descendants().Count( element => element.Name.LocalName == "tr" ) == 3 );
        Check( xml.Descendants().Count( element => element.Attribute( "scope" )?.Value == "row" ) == 3 );
        Execute( studio, "table-delete-column", "table-delete-row" );
        studio.DialogAnswers.Table = ( target, initial ) =>
        {
            Check( target is { Existing: true, Rows: 2, Columns: 2 } && initial == TableOperation.Caption );
            return Task.FromResult<TableEdit?>( new( TableOperation.Caption, Caption: "Updated data" ) );
        };
        Execute( studio, "table-caption" );
        var updated = buffer.Draft;
        xml = XDocument.Parse( updated );
        Check( xml.Descendants().Single( element => element.Name.LocalName == "caption" ).Value == "Updated data" );
        Check( GuiListElement( xml, "mark" ).Name.LocalName == "strong" && GuiListElement( xml, "old" ).Attribute( "href" )?.Value == "#a" );
        Execute( studio, "undo" );
        Check( buffer.Draft != updated );
        Execute( studio, "redo" );
        Check( buffer.Draft == updated && Preserved( original, baseline ) );
        Execute( studio, "apply-drafts", "view-design" );
        var grid = studio.Views[ BookSide.Revision ].DesignFlow!.GetVisualDescendants().OfType<Grid>().Single( control => control.Classes.Contains( "studio-design-table" ) );
        Check( grid.RowDefinitions.Count == 2 && grid.ColumnDefinitions.Count == 2 && grid.Children.Count == 4 );
        Check( studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == updated && !buffer.Modified );
        studio.CloseTestSession();
    }
}
