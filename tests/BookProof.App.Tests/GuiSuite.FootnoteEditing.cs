using System.Xml.Linq;
using Avalonia.Automation;

internal sealed partial class GuiSuite
{
    private void FootnoteEditing()
    {
        foreach ( var mode in new[] { "view-code", "view-design" } )
        {
            Test( $"{mode} creates and edits reciprocal semantic footnotes through the normal shell and preserves Original and shared history",
                () => CheckFootnoteWorkflow( mode ) );
        }

        Test( "Footnote commands protect Original invalid drafts and restrictive profiles and discard a stale dialog after another draft changes",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var original = LinkBook();
            var baseline = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            studio.DialogAnswers.Footnote = ( _, _ ) => throw new Exception( "A protected source opened the footnote editor" );
            Execute( studio, "insert-footnote" );
            Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            code.Text = "<html";
            Execute( studio, "insert-footnote" );
            Check( buffer.Draft == "<html" && buffer.Error is not null );
            Execute( studio, "undo" );
            code.Select( code.Text.IndexOf( "Alpha", StringComparison.Ordinal ) + 2, 0 );
            code.TextArea.Focus();
            var before = buffer.Draft;
            var profile = studio.Session.Project.Profile;
            ChangeProfile( studio, current => current with
            {
                AllowedElements = ValidationProfile.Set( [] )
            } );
            studio.DialogAnswers.Footnote = ( _, canSet ) =>
            {
                Check( !canSet );
                return Task.FromResult<FootnoteEdit?>( new( "1", "Note" ) );
            };
            Execute( studio, "insert-footnote" );
            Check( buffer.Draft == before );
            studio.Session.ChangeValidationProfile( profile );
            var entered = new TaskCompletionSource();
            var choice = new TaskCompletionSource<FootnoteEdit?>();
            studio.DialogAnswers.Footnote = ( _, _ ) =>
            {
                entered.SetResult();
                return choice.Task;
            };
            var editing = studio.ExecuteAsync( "insert-footnote" );
            Pump( entered.Task );
            var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            var newer = other.Draft + "<!-- newer unrelated draft -->";
            studio.Session.UpdateDraft( other, newer );
            choice.SetResult( new( "1", "Note" ) );
            Pump( editing );
            Check( buffer.Draft == before && other.Draft == newer && studio.GlobalStatus.Text == UiText.FootnoteEditContextChanged );
            Check( Preserved( original, baseline ) );
            studio.CloseTestSession();
        } );

        Test( "The native footnote dialog exposes accessible fields and themed geometry and returns the complete edit",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var dialog = Track( new FootnoteDialog( new( false, "book.xhtml", "book.xhtml", "1", "", "↩", 0 ), true ) );
            var editing = dialog.ShowDialog<FootnoteEdit?>( studio );
            Dispatcher.UIThread.RunJobs();
            var label = dialog.FindControl<TextBox>( "FootnoteLabel" )!;
            var text = dialog.FindControl<TextBox>( "FootnoteText" )!;
            var backlink = dialog.FindControl<TextBox>( "FootnoteBacklink" )!;
            Check( AutomationProperties.GetName( label ) == UiText.FootnoteReferenceLabel );
            Check( AutomationProperties.GetName( text ) == UiText.FootnoteBodyText && AutomationProperties.GetName( backlink ) == UiText.FootnoteBacklinkLabel );
            Check( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.FootnoteDialog.Width" )! );
            Check( text.Height == ( double ) dialog.FindResource( "Studio.Layout.FootnoteDialog.TextHeight" )! && text.AcceptsReturn );
            label.Text = "[1]";
            text.Text = "Č & 😀";
            backlink.Text = "return";
            var apply = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, UiText.ApplyFootnote ) );
            apply.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( editing );
            Check( editing.GetAwaiter().GetResult() is { Label: "[1]", Text: "Č & 😀", Backlink: "return" } );
            studio.CloseTestSession();
        } );
    }

    private void CheckFootnoteWorkflow( string mode )
    {
        var studio = OpenStudio( "edit" );
        var original = LinkBook();
        var baseline = Snapshot( original );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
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
        studio.DialogAnswers.Footnote = ( target, canSet ) =>
        {
            Check( !target.Existing && canSet );
            return Task.FromResult<FootnoteEdit?>( new( "[1]", "First note" ) );
        };
        Execute( studio, "insert-footnote" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var created = buffer.Draft;
        var xml = XDocument.Parse( created );
        Check( xml.Descendants().Any( element => element.Attribute( "role" )?.Value == "doc-footnote" ), studio.GlobalStatus.Text ?? "Footnote was not inserted" );
        Check( !buffer.Modified && buffer.Error is null );
        studio.DialogAnswers.Footnote = ( target, _ ) =>
        {
            Check( target is { Existing: true, Label: "[1]", Text: "First note", References: 1 } );
            return Task.FromResult<FootnoteEdit?>( new( "[2]", "Updated note", "return" ) );
        };
        Execute( studio, "insert-footnote" );
        var updated = buffer.Draft;
        xml = XDocument.Parse( updated );
        Check( xml.Descendants().Single( element => element.Attribute( "role" )?.Value == "doc-noteref" ).Value == "[2]" );
        Check( xml.Descendants().Single( element => element.Attribute( "role" )?.Value == "doc-footnote" ).Value == "Updated notereturn" );
        Check( GuiListElement( xml, "mark" ).Name.LocalName == "strong" && GuiListElement( xml, "old" ).Attribute( "href" )?.Value == "#a" );
        Execute( studio, "undo" );
        Check( buffer.Draft == created );
        Execute( studio, "redo", "view-split" );
        Check( buffer.Draft == updated && Preserved( original, baseline ) );
        Check( studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == updated );
        studio.CloseTestSession();
    }
}
