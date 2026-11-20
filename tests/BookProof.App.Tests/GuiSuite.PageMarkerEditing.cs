using System.Xml.Linq;
using Avalonia.Automation;

internal sealed partial class GuiSuite
{
    private void PageMarkerEditing()
    {
        foreach ( var mode in new[] { "view-code", "view-design" } )
        {
            Test( $"{mode} inserts and edits page markers within words without adding text and shares undo across views",
                () => CheckPageMarkerWorkflow( mode ) );
        }
        Test( "Page marker commands protect Original invalid drafts and restricted profiles and reject stale source contexts",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Original, LinkBook() ) );
            studio.DialogAnswers.PageMarker = ( _, _ ) => throw new Exception( "A protected source opened the page marker editor" );
            Execute( studio, "insert-page" );
            Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            code.Text = "<html";
            Execute( studio, "insert-page" );
            Check( buffer.Draft == "<html" && buffer.Error is not null );
            Execute( studio, "undo" );
            code.Select( code.Text.IndexOf( "Alpha", StringComparison.Ordinal ) + 2, 0 );
            code.TextArea.Focus();
            var before = buffer.Draft;
            var profile = studio.Session.Project.Profile;
            ChangeProfile( studio, current => current with
            {
                AllowedAttributes = ValidationProfile.Set( [] )
            } );
            studio.DialogAnswers.PageMarker = ( _, canSet ) =>
            {
                Check( !canSet );
                return Task.FromResult<PageMarkerEdit?>( new( "1", "page-test" ) );
            };
            Execute( studio, "insert-page" );
            Check( buffer.Draft == before );
            studio.Session.ChangeValidationProfile( profile );
            var entered = new TaskCompletionSource();
            var choice = new TaskCompletionSource<PageMarkerEdit?>();
            studio.DialogAnswers.PageMarker = ( _, _ ) =>
            {
                entered.SetResult();
                return choice.Task;
            };
            var editing = studio.ExecuteAsync( "insert-page" );
            Pump( entered.Task );
            code.Text = before + "<!-- newer draft -->";
            var newer = buffer.Draft;
            choice.SetResult( new( "1", "page-test" ) );
            Pump( editing );
            Check( buffer.Draft == newer && studio.GlobalStatus.Text == UiText.PageMarkerEditContextChanged );
            studio.CloseTestSession();
        } );
        Test( "The native page marker editor exposes accessible label and ID fields with theme-owned geometry",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var dialog = Track( new PageMarkerDialog( new( false, "1", "page-one" ), true ) );
            var editing = dialog.ShowDialog<PageMarkerEdit?>( studio );
            Dispatcher.UIThread.RunJobs();
            var label = dialog.FindControl<TextBox>( "PageMarkerLabel" )!;
            var id = dialog.FindControl<TextBox>( "PageMarkerId" )!;
            Check( AutomationProperties.GetName( label ) == UiText.PrintedPageLabel && AutomationProperties.GetName( id ) == UiText.PageMarkerElementId );
            Check( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.PageMarkerDialog.Width" )! );
            label.Text = "xvii";
            id.Text = "page-seventeen";
            dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, UiText.ApplyPageMarker ) ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( editing );
            Check( editing.GetAwaiter().GetResult() is { Label: "xvii", Id: "page-seventeen" } );
            studio.CloseTestSession();
        } );
    }

    private void CheckPageMarkerWorkflow( string mode )
    {
        var studio = OpenStudio( "edit" );
        var original = LinkBook();
        var baseline = Snapshot( original );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
        var before = TextProjection.Build( studio.Session.Project.After!, new() ).Text;
        Execute( studio, mode );
        if ( mode == "view-code" )
        {
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            code.Select( code.Text.IndexOf( "Alpha", StringComparison.Ordinal ) + 2, 0 );
            code.TextArea.Focus();
        }
        else
        {
            var paragraph = ( EditableDesignParagraph ) studio.Views[ BookSide.Revision ].DesignBlocks.Single( item => item.Value.Tag is DocumentLocation { ElementId: "a" } ).Value;
            paragraph.OpenEditor( 2, 2 );
        }
        studio.DialogAnswers.PageMarker = ( target, canSet ) =>
        {
            Check( !target.Existing && canSet );
            return Task.FromResult<PageMarkerEdit?>( new( "xvii", "proof-page" ) );
        };
        Execute( studio, "insert-page" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var created = buffer.Draft;
        var xml = XDocument.Parse( created );
        Check( GuiListElement( xml, "proof-page" ).Value.Length == 0 && GuiListElement( xml, "a" ).Value == "Alpha bold", studio.GlobalStatus.Text ?? "Page marker did not preserve the word" );
        studio.DialogAnswers.PageMarker = ( target, _ ) =>
        {
            Check( target is { Existing: true, Id: "proof-page", Label: "xvii" } );
            return Task.FromResult<PageMarkerEdit?>( new( "xviii", "proof-next" ) );
        };
        Execute( studio, "insert-page" );
        var updated = buffer.Draft;
        xml = XDocument.Parse( updated );
        Check( GuiListElement( xml, "proof-next" ).Attribute( "aria-label" )?.Value == "xviii" );
        Check( GuiListElement( xml, "mark" ).Name.LocalName == "strong" && TextProjection.Build( studio.Session.Project.After!, new() ).Text == before );
        Execute( studio, "undo" );
        Check( buffer.Draft == created );
        Execute( studio, "redo", "view-split" );
        Check( buffer.Draft == updated && Preserved( original, baseline ) );
        studio.CloseTestSession();
    }
}
