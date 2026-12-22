using Avalonia.Automation;

namespace Vipl.BookProof.App.Tests;

public sealed partial class EditingChecks
{
    // Introduced by c65b15d9 "Implement word-preserving page marker editing and XML link renames" (no issue cited):
    // page marker commands protect the Original, invalid drafts and restricted profiles and reject stale source
    // contexts.
    [ AvaloniaFact( DisplayName = "Page marker commands protect Original invalid drafts and restricted profiles and reject stale source contexts" ) ]
    public void PageMarkerCommandsProtectOriginalInvalidDrafts()
    {
        var studio = OpenStudio( "edit" );
        Pump( studio.LoadBookAsync( BookSide.Original, LinkBook() ) );
        studio.DialogAnswers.PageMarker = ( _, _ ) => throw new CheckFailedException( "A protected source opened the page marker editor" );
        var ( code, buffer, before, profile ) = RefuseOriginalAndInvalidDraft( studio, new( "insert-page", current => current with
        {
            AllowedAttributes = ValidationProfile.Set( [] )
        } ) );
        var restricted = new AskedDialog<bool>();
        studio.DialogAnswers.PageMarker = ( _, canSet ) => restricted.Answer( canSet, new PageMarkerEdit( "1", "page-test" ) );
        RestrictedCommandKeepsDraft( studio, "insert-page", buffer, before, profile );
        Assert.False( restricted.Request );
        var held = new HeldAnswer<PageMarkerEdit>();
        studio.DialogAnswers.PageMarker = ( _, _ ) => held.Ask();
        var editing = held.Show( studio, "insert-page" );
        code.Text = before + "<!-- newer draft -->";
        var newer = buffer.Draft;
        held.Close( new( "1", "page-test" ) );
        Pump( editing );
        Assert.True( buffer.Draft == newer && studio.GlobalStatus.Text == RichContentText.PageMarkerEditContextChanged );
    }

    [ AvaloniaFact( DisplayName = "The native page marker editor exposes accessible label and ID fields with theme-owned geometry" ) ]
    public void NativePageMarkerEditorExposesAccessibleLabel()
    {
        var studio = OpenStudio( "edit" );
        var dialog = TrackView( new PageMarkerDialog( new( false, "1", "page-one" ), true ) );
        var editing = dialog.ShowDialog<PageMarkerEdit?>( studio );
        Dispatcher.UIThread.RunJobs();
        var label = dialog.FindControl<TextBox>( "PageMarkerLabel" )!;
        var id = dialog.FindControl<TextBox>( "PageMarkerId" )!;
        Assert.True( AutomationProperties.GetName( label ) == RichContentText.PrintedPageLabel && AutomationProperties.GetName( id ) == RichContentText.PageMarkerElementId );
        Assert.True( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.PageMarkerDialog.Width" )! );
        label.Text = "xvii";
        id.Text = "page-seventeen";
        dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, RichContentText.ApplyPageMarker ) ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( editing );
        Assert.True( editing.GetAwaiter().GetResult() is { Label: "xvii", Id: "page-seventeen" } );
    }

    [ AvaloniaTheory( DisplayName = "Page markers are inserted and edited within words without adding text and Undo is shared across views" ) ]
    [ InlineData( "view-code" ), InlineData( "view-design" ) ]
    public void CheckPageMarkerWorkflow( string mode )
    {
        var ( studio, original, baseline ) = OpenLinkBooks();
        var before = TextProjection.Build( studio.Session.Project.After!, new() ).Text;
        PlaceLinkBookCaret( studio, mode, 2 );
        var inserting = new AskedDialog<( SourcePageMarkerTarget Target, bool CanSet )>();
        studio.DialogAnswers.PageMarker = ( target, canSet ) => inserting.Answer( ( target, canSet ), new PageMarkerEdit( "xvii", "proof-page" ) );
        var ( buffer, created, xml ) = ExecuteOnLinkBook( studio, "insert-page" );
        Assert.True( !inserting.Request.Target.Existing && inserting.Request.CanSet );
        Assert.True( GuiListElement( xml, "proof-page" ).Value.Length == 0 && GuiListElement( xml, "a" ).Value == "Alpha bold", studio.GlobalStatus.Text ?? "Page marker did not preserve the word" );
        var editing = new AskedDialog<SourcePageMarkerTarget>();
        studio.DialogAnswers.PageMarker = ( target, _ ) => editing.Answer( target, new PageMarkerEdit( "xviii", "proof-next" ) );
        Execute( studio, "insert-page" );
        Assert.True( editing.Request is { Existing: true, Id: "proof-page", Label: "xvii" } );
        ( var updated, xml ) = ParsedDraft( buffer );
        Assert.Equal( "xviii", GuiListElement( xml, "proof-next" ).Attribute( "aria-label" )?.Value );
        Assert.True( GuiListElement( xml, "mark" ).Name.LocalName == "strong" && TextProjection.Build( studio.Session.Project.After!, new() ).Text == before );
        UndoThenRedoInSplit( studio, buffer, created, updated );
        Assert.True( Preserved( original, baseline ) );
    }
}
