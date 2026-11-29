using System.Xml.Linq;
using Avalonia.Automation;

internal sealed partial class GuiSuite
{
    private void TableEditing()
    {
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
        Test( "Table commands protect Original invalid drafts and profile restrictions and discard changed dialog contexts",
            () =>
        {
            var studio = OpenStudio();
            var original = LinkBook();
            var baseline = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            studio.DialogAnswers.Table = ( _, _ ) => throw new Exception( "A protected source must not open the table editor" );
            Execute( studio, "insert-table" );
            Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            code.Text = "<html";
            Execute( studio, "insert-table" );
            Check( buffer.Draft == "<html" && buffer.Error is not null );
            Execute( studio, "undo" );
            code.Select( code.Text.IndexOf( "Alpha", StringComparison.Ordinal ) + 1, 0 );
            var profile = studio.Session.Project.Profile;
            ChangeProfile( studio, current => current with
            {
                AllowedElements = ValidationProfile.Set( [] )
            } );
            studio.DialogAnswers.Table = ( _, _ ) => Task.FromResult<TableEdit?>( new( TableOperation.Insert ) );
            var before = buffer.Draft;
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
            Check( buffer.Draft == newer && studio.GlobalStatus.Text == UiText.TableEditContextChanged );
            Check( Preserved( original, baseline ) );
            studio.CloseTestSession();
        } );
        Test( "The native table dialog exposes accessible dimensions caption and operation choices and rejects invalid creation sizes",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var dialog = Track( new SourceTableDialog( new( false, 0, 0, 0, 0, "" ), TableOperation.Insert ) );
            var editing = dialog.ShowDialog<TableEdit?>( studio );
            Dispatcher.UIThread.RunJobs();
            var rows = dialog.FindControl<TextBox>( "TableRows" )!;
            var columns = dialog.FindControl<TextBox>( "TableColumns" )!;
            var apply = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, UiText.ApplyToDrafts ) );
            rows.Text = "0";
            apply.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Check( dialog.IsVisible && AutomationProperties.GetName( rows ) == UiText.TableRows );
            Check( AutomationProperties.GetName( dialog.FindControl<ComboBox>( "TableOperation" )! ) == UiText.TableOperation );
            Check( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.SourceTableDialog.Width" )! );
            rows.Text = "2";
            columns.Text = "3";
            dialog.FindControl<TextBox>( "TableCaption" )!.Text = "Caption & identity";
            apply.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( editing );
            Check( editing.GetAwaiter().GetResult() is { Operation: TableOperation.Insert, Rows: 2, Columns: 3, Caption: "Caption & identity", HeaderRow: true } );
            studio.CloseTestSession();
        } );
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
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        Check( buffer.Modified && buffer.Error is null );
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
