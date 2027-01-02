using System.Xml.Linq;
using Avalonia.Automation;
using Avalonia.Media.Imaging;

namespace Vipl.BookProof.App.Tests;

public sealed partial class EditingChecks
{
    private static ImageAsset GuiImageAsset() => ImageAsset.Create( "diagram.png", Convert.FromBase64String( GuiImagePng ) );

    // Introduced by f3a1882a "Import image resources and edit accessible XHTML image properties" (no issue cited):
    // image commands protect the Original, invalid drafts and profiles, and a refused import leaks no resources.
    // Issue #501 (TD-54): the refusing Code editor is not read, so it is a discard.
    [ AvaloniaFact( DisplayName = "Image commands protect Original invalid drafts and profiles without leaking resources from refused imports" ) ]
    public void ImageCommandsProtectOriginalInvalidDrafts()
    {
        var ( studio, original, baseline ) = OpenLinkOriginal();
        studio.DialogAnswers.Image = _ => throw new CheckFailedException( "A protected source must not open the image editor" );
        var ( _, buffer, before, profile ) = RefuseOriginalAndInvalidDraft( studio, new( "insert-image", NoElementsAllowed, AlphaOffset: 0, Focus: false, RequireError: false ) );
        var resources = studio.Session.Project.After!.Resources.Count;
        var restricted = new AskedDialog<ImageDialogRequest>();
        studio.DialogAnswers.Image = request => restricted.Answer( request, new ImageDialogChoice( new( "", "Image" ), GuiImageAsset() ) );
        Execute( studio, "insert-image" );
        Assert.False( restricted.Request.CanSet );
        Assert.True( buffer.Draft == before && studio.Session.Project.After!.Resources.Count == resources );
        studio.Session.ChangeValidationProfile( profile );
        var other = WriteDraft( studio, "second.xhtml", "<html" );
        studio.DialogAnswers.Image = _ => Task.FromResult<ImageDialogChoice?>( new( new( "", "Image" ), GuiImageAsset() ) );
        Execute( studio, "insert-image" );
        Assert.True( other.Draft == "<html" && buffer.Draft == before && studio.Session.Project.After!.Resources.Count == resources );
        Assert.True( Preserved( original, baseline ) );
    }

    [ AvaloniaFact( DisplayName = "Image dialogs discard source selection profile and resource changes before import" ) ]
    public void ImageDialogsDiscardSourceSelectionProfile()
    {
        var ( studio, buffer ) = OpenLinkBookCodeBuffer();
        var source = buffer.Draft;
        var resourceCount = studio.Session.Project.After!.Resources.Count;
        foreach ( var change in new[] { "selection", "source", "profile", "resource" } )
        {
            studio.ActivateBookSource( BookSide.Revision, buffer.Path );
            Pump( studio.RefreshLiveAsync( false ) );
            var code = studio.Views[ BookSide.Revision ].Editors[ buffer.Path ];
            code.Text = source;
            code.Select( source.IndexOf( "Alpha", StringComparison.Ordinal ), 0 );
            code.TextArea.Focus();
            var held = new HeldAnswer<ImageDialogChoice>();
            studio.DialogAnswers.Image = _ => held.Ask();
            var editing = held.Show( studio, "insert-image" );
            var expected = source;
            switch ( change )
            {
                case "selection":
                    code.CaretOffset ++;
                    break;
                case "source":
                    expected += "<!-- newer source -->";
                    code.Text = expected;
                    break;
                case "profile":
                    AllowAttribute( studio, "data-image-test" );
                    break;
                default:
                    studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
                    break;
            }
            held.Close( new( new( "", "Image" ), GuiImageAsset() ) );
            Pump( editing );
            Assert.True( buffer.Draft == expected && studio.GlobalStatus.Text == RichContentText.ImageEditContextChanged, change );
            Assert.True( studio.Session.Project.After!.Resources.Count == resourceCount );
        }
    }

    [ AvaloniaFact( DisplayName = "The native image editor reads an injected picker file retries bad images and validates dimensions with themed accessible fields" ) ]
    public void ImageEditorRetriesBadImages()
    {
        var studio = OpenStudio( "edit" );
        var path = Path.Combine( TempDirectory, "import.png" );
        File.WriteAllBytes( path, [ 1, 2, 3 ] );
        studio.Files.Pick = ( _, patterns ) =>
        {
            Assert.True( patterns.Contains( "*.png" ) && patterns.Contains( "*.webp" ) );
            return Task.FromResult<string?>( path );
        };
        var dialog = TrackView( new SourceImageDialog( StudioDialogs.ImageFilesOf( studio.Storage ), new( new( false, "", "", "", "", "" ), null, [], true ) ) );
        var editing = dialog.ShowDialog<ImageDialogChoice?>( studio );
        Dispatcher.UIThread.RunJobs();
        var import = dialog.FindControl<Button>( "ImageImport" )!;
        var apply = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, RichContentText.ApplyImage ) );
        import.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        WaitForUi( () => import.IsEnabled && dialog.GetVisualDescendants().OfType<TextBlock>().Any( text => text.Text == RichContentText.ImageFormatNotSupported ) );
        Assert.True( !apply.IsEnabled && dialog.IsVisible );
        File.WriteAllBytes( path, Convert.FromBase64String( GuiImagePng ) );
        import.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        WaitForUi( () => apply.IsEnabled );
        var alt = dialog.FindControl<TextBox>( "ImageAlternativeText" )!;
        var width = dialog.FindControl<TextBox>( "ImageWidth" )!;
        alt.Text = "Read diagram";
        width.Text = "0";
        apply.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Assert.True( dialog.IsVisible && AutomationProperties.GetName( alt ) == RichContentText.ImageAlternativeText );
        Assert.True( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.SourceImageDialog.Width" )! );
        width.Text = "12";
        dialog.FindControl<TextBox>( "ImageDescription" )!.Text = "Detailed diagram";
        apply.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( editing );
        var choice = editing.GetAwaiter().GetResult();
        Assert.True( choice is { Asset.Name: "import.png", Image: { Width: 12, Height: null, AlternativeText: "Read diagram", Description: "Detailed diagram" } } );
    }

    [ AvaloniaFact( DisplayName = "Selected image and figure alignment keep authored attributes and restore the original classes on Undo" ) ]
    public void CheckImageAlignment()
    {
        const string figure = "<figure id='illustration' class='original-figure'><a href='#illustration'><img id='diagram' class='original-image' src='diagram.png' alt='Diagram' width='40' height='30'/></a><figcaption>Caption</figcaption></figure>";
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Images</title></head><body><p>Before</p>" + figure + "</body></html>";
        var studio = OpenRevisionSource( source );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Before", 2 );
        Execute( studio, "image-align" );
        Assert.True( studio.GlobalStatus.Text == ControlsText.SelectMatchingDocumentObject );
        foreach ( var ( marker, id, property, value ) in new[]
        {
            ( "original-image", "diagram", CssProperties.MarginLeft, "auto" ),
            ( "original-figure", "illustration", CssProperties.TextAlign, "center" )
        } )
        {
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", marker, 2 );
            foreach ( var label in new[] { ControlsText.Cancel, ControlsText.Apply } )
            {
                var ( dialog, command ) = OpenViewDialog<ImageAlignmentDialog>( studio, "image-align" );
                InvokeTextDialogButton( dialog, label, command );
                var book = studio.Session.Project.After!;
                if ( label == ControlsText.Cancel )
                {
                    Assert.True( code.Text == source && book.GetDocumentSource( "book.xhtml" ) == source );
                    continue;
                }
                using var design = new DesignDocument( book.GetDocumentSource( "book.xhtml" ), book, "book.xhtml" );
                var target = design.Body!.QuerySelector( "#" + id )!;
                var image = design.Body.QuerySelector( "#diagram" )!;
                Assert.True( target.ClassList.Contains( marker ) && target.ClassList.Length == 3 );
                Assert.True( DesignDocument.ComputedValue( target, property ) == value );
                Assert.True( image.GetAttribute( "src" ) == "diagram.png" && image.GetAttribute( "alt" ) == "Diagram" );
                Assert.True( image.GetAttribute( "width" ) == "40" && image.GetAttribute( "height" ) == "30" && image.ParentElement?.GetAttribute( "href" ) == "#illustration" );
            }
            UndoRestoresChapter( studio, source );
        }
    }

    [ AvaloniaFact( DisplayName = "Image removal honors Cancel and can be undone after confirmation" ) ]
    public void CheckRemoveImageConfirmation()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Images</title></head><body>"
            + "<p id='lead'>Before<img alt='Keep context' src='diagram.png'/>after</p></body></html>";
        CheckContentRemovalConfirmation( source, "Keep context", "image-remove", "StudioRemoveImageDialog", RichContentText.RibbonRemoveImage, "Beforeafter" );
    }

    private void CheckContentRemovalConfirmation( string source, string marker, string id, string dialogName, string confirm, string remaining )
    {
        var studio = OpenRevisionSource( source );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", marker, 2 );
        var original = code.Text;
        foreach ( var label in new[] { ControlsText.Cancel, confirm } )
        {
            var command = studio.ExecuteAsync( id );
            WaitForUi( () => studio.OwnedWindows.Any( window => window.Name == dialogName ) || command.IsCompleted );
            var dialog = studio.OwnedWindows.Single( window => window.Name == dialogName );
            var choice = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, label ) );
            choice.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( command );
            var updated = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            Assert.True( label == ControlsText.Cancel ? updated == original : updated.Contains( remaining, StringComparison.Ordinal ) && !updated.Contains( marker, StringComparison.Ordinal ) );
        }
        Execute( studio, "undo" );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == original );
        studio.CloseTestSession();
    }

    // #753. Exercise both editor surfaces on Windows and capture the changed object.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaTheory( DisplayName = "An image is imported with manifest registration and its accessible attributes are edited through shared draft history" ) ]
    [ InlineData( "view-code" ), InlineData( "view-design" ) ]
    public void CheckImageWorkflow( string mode )
    {
        var ( studio, original, baseline ) = OpenLinkBooks();
        PlaceLinkBookCaret( studio, mode, 2 );
        var other = AppendToDraft( studio, "second.xhtml", "<!-- other draft -->" );
        var preceding = other.Draft;
        var inserting = new AskedDialog<ImageDialogRequest>();
        studio.DialogAnswers.Image = request => inserting.Answer( request, new ImageDialogChoice( new( "", "Initial diagram", 20, 30, "Initial description" ), GuiImageAsset() ) );
        Execute( studio, "insert-image" );
        Assert.True( !inserting.Request.Target.Existing && inserting.Request.CanSet );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        Assert.True( !buffer.Modified && !other.Modified && other.Draft == preceding );
        var imported = buffer.Draft;
        var imagePath = Book.ResolvePath( buffer.Path, XDocument.Parse( imported ).Descendants().Attributes( "src" ).Single().Value );
        Assert.True( studio.Session.Project.After!.Resources[ imagePath ].SequenceEqual( GuiImageAsset().Bytes ) );
        if ( mode == "view-code" )
        {
            var code = studio.Views[ BookSide.Revision ].Editors[ buffer.Path ];
            PlaceCaretInText( code, "<img", 1 );
        }
        else
        {
            var target = studio.EditorHost.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( "studio-design-image-target" ) );
            target.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        }
        var editing = new AskedDialog<ImageDialogRequest>();
        studio.DialogAnswers.Image = request => editing.Answer( request, new ImageDialogChoice( new( imagePath, "Changed diagram", 12, 18, "Detailed diagram" ) ) );
        Execute( studio, "insert-image" );
        Assert.True( editing.Request.Target.Existing && editing.Request.Path == imagePath && editing.Request.Target.Description == "Initial description" );
        var changed = buffer.Draft;
        Assert.True( buffer.Modified && changed != imported && buffer.Error is null );
        Execute( studio, "undo" );
        Assert.True( buffer.Draft == imported );
        Execute( studio, "redo" );
        Assert.True( buffer.Draft == changed );
        Execute( studio, "apply-drafts", "view-design" );
        var native = studio.EditorHost.GetVisualDescendants().OfType<Image>().Single( control => AutomationProperties.GetName( control ) == "Changed diagram" );
        WaitForUi( () => native.Source is Bitmap );
        SaveLaidOutCapture( studio, $"win19-753-image-{mode}.png" );
        Assert.True( native.MaxWidth == 12 * studio.State.ViewFor( BookSide.Revision, buffer.Path ).Zoom );
        Assert.True( AutomationProperties.GetHelpText( native ) == "Detailed diagram" && Preserved( original, baseline ) );
    }
}
