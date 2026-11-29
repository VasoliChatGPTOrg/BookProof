using System.Xml.Linq;
using Avalonia.Automation;
using Avalonia.Media.Imaging;

internal sealed partial class GuiSuite
{
    private const string GuiImagePng = "iVBORw0KGgoAAAANSUhEUgAAAAIAAAADCAIAAAA2iEnWAAAAEElEQVR4nGMwDi0HIgYUCgA9PgX7e7qCYAAAAABJRU5ErkJggg==";

    private static ImageAsset GuiImageAsset() => ImageAsset.Create( "diagram.png", Convert.FromBase64String( GuiImagePng ) );

    private void ImageEditing()
    {
        Test( "Image removal honors Cancel and can be undone after confirmation", CheckRemoveImageConfirmation );
        Test( "Selected image and figure alignment keep authored attributes and restore the original classes on Undo", CheckImageAlignment );
        foreach ( var mode in new[] { "view-code", "view-design" } )
        {
            Test( $"{mode} imports an image with manifest registration and edits accessible attributes through shared draft history",
                () => CheckImageWorkflow( mode ) );
        }
        Test( "Image commands protect Original invalid drafts and profiles without leaking resources from refused imports",
            () =>
        {
            var studio = OpenStudio();
            var original = LinkBook();
            var baseline = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            studio.DialogAnswers.Image = _ => throw new Exception( "A protected source must not open the image editor" );
            Execute( studio, "insert-image" );
            Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            code.Text = "<html";
            Execute( studio, "insert-image" );
            Check( buffer.Draft == "<html" );
            Execute( studio, "undo" );
            code.Select( code.Text.IndexOf( "Alpha", StringComparison.Ordinal ), 0 );
            var profile = studio.Session.Project.Profile;
            ChangeProfile( studio, current => current with
            {
                AllowedElements = ValidationProfile.Set( [] )
            } );
            var before = buffer.Draft;
            var resources = studio.Session.Project.After!.Resources.Count;
            studio.DialogAnswers.Image = request =>
            {
                Check( !request.CanSet );
                return Task.FromResult<ImageDialogChoice?>( new( new( "", "Image" ), GuiImageAsset() ) );
            };
            Execute( studio, "insert-image" );
            Check( buffer.Draft == before && studio.Session.Project.After!.Resources.Count == resources );
            studio.Session.ChangeValidationProfile( profile );
            var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( other, "<html" );
            studio.DialogAnswers.Image = _ => Task.FromResult<ImageDialogChoice?>( new( new( "", "Image" ), GuiImageAsset() ) );
            Execute( studio, "insert-image" );
            Check( other.Draft == "<html" && buffer.Draft == before && studio.Session.Project.After!.Resources.Count == resources );
            Check( Preserved( original, baseline ) );
            studio.CloseTestSession();
        } );
        Test( "Image dialogs discard source selection profile and resource changes before import",
            () =>
        {
            var studio = OpenRevision( LinkBook() );
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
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
                var entered = new TaskCompletionSource();
                var choice = new TaskCompletionSource<ImageDialogChoice?>();
                studio.DialogAnswers.Image = _ =>
                {
                    entered.SetResult();
                    return choice.Task;
                };
                var editing = studio.ExecuteAsync( "insert-image" );
                Pump( entered.Task );
                var expected = source;
                if ( change == "selection" )
                {
                    code.CaretOffset ++;
                }
                else if ( change == "source" )
                {
                    expected += "<!-- newer source -->";
                    code.Text = expected;
                }
                else if ( change == "profile" )
                {
                    ChangeProfile( studio, profile => profile with
                    {
                        AllowedAttributes = With( profile.AllowedAttributes, "data-image-test" )
                    } );
                }
                else
                {
                    studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
                }
                choice.SetResult( new( new( "", "Image" ), GuiImageAsset() ) );
                Pump( editing );
                Check( buffer.Draft == expected && studio.GlobalStatus.Text == UiText.ImageEditContextChanged, change );
                Check( studio.Session.Project.After!.Resources.Count == resourceCount );
            }
            studio.CloseTestSession();
        } );
        Test( "The native image editor reads an injected picker file retries bad images and validates dimensions with themed accessible fields",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var path = Path.Combine( temp, "import.png" );
            File.WriteAllBytes( path, [ 1, 2, 3 ] );
            studio.Files.Pick = ( _, patterns ) =>
            {
                Check( patterns.Contains( "*.png" ) && patterns.Contains( "*.webp" ) );
                return Task.FromResult<string?>( path );
            };
            var dialog = Track( new SourceImageDialog( studio.Storage, new( new( false, "", "", "", "", "" ), null, [], true ) ) );
            var editing = dialog.ShowDialog<ImageDialogChoice?>( studio );
            Dispatcher.UIThread.RunJobs();
            var import = dialog.FindControl<Button>( "ImageImport" )!;
            var apply = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, UiText.ApplyImage ) );
            import.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            WaitForUi( () => import.IsEnabled && dialog.GetVisualDescendants().OfType<TextBlock>().Any( text => text.Text == BookProof.Core.Localization.ErrorText.ImageFormatNotSupported ) );
            Check( !apply.IsEnabled && dialog.IsVisible );
            File.WriteAllBytes( path, Convert.FromBase64String( GuiImagePng ) );
            import.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            WaitForUi( () => apply.IsEnabled );
            var alt = dialog.FindControl<TextBox>( "ImageAlternativeText" )!;
            var width = dialog.FindControl<TextBox>( "ImageWidth" )!;
            alt.Text = "Read diagram";
            width.Text = "0";
            apply.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Check( dialog.IsVisible && AutomationProperties.GetName( alt ) == UiText.ImageAlternativeText );
            Check( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.SourceImageDialog.Width" )! );
            width.Text = "12";
            dialog.FindControl<TextBox>( "ImageDescription" )!.Text = "Detailed diagram";
            apply.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( editing );
            var choice = editing.GetAwaiter().GetResult();
            Check( choice is { Asset: { Name: "import.png" }, Image: { Width: 12, Height: null, AlternativeText: "Read diagram", Description: "Detailed diagram" } } );
            studio.CloseTestSession();
        } );
    }

    private void CheckImageAlignment()
    {
        const string figure = "<figure id='illustration' class='original-figure'><a href='#illustration'><img id='diagram' class='original-image' src='diagram.png' alt='Diagram' width='40' height='30'/></a><figcaption>Caption</figcaption></figure>";
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Images</title></head><body><p>Before</p>" + figure + "</body></html>";
        var studio = OpenRevisionSource( source );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Before", 2 );
        Execute( studio, "image-align" );
        Check( studio.GlobalStatus.Text == UiText.SelectMatchingDocumentObject );
        foreach ( var ( marker, id, property, value ) in new[]
        {
            ( "original-image", "diagram", CssProperties.MarginLeft, "auto" ),
            ( "original-figure", "illustration", CssProperties.TextAlign, "center" )
        } )
        {
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", marker, 2 );
            foreach ( var label in new[] { UiText.Cancel, UiText.Apply } )
            {
                var ( dialog, command ) = OpenTextDialog<ImageAlignmentDialog>( studio, "image-align" );
                InvokeTextDialogButton( dialog, label, command );
                var book = studio.Session.Project.After!;
                if ( label == UiText.Cancel )
                {
                    Check( code.Text == source && book.GetDocumentSource( "book.xhtml" ) == source );
                    continue;
                }
                using var design = new DesignDocument( book.GetDocumentSource( "book.xhtml" ), book, "book.xhtml" );
                var target = design.Body!.QuerySelector( "#" + id )!;
                var image = design.Body.QuerySelector( "#diagram" )!;
                Check( target.ClassList.Contains( marker ) && target.ClassList.Length == 3 );
                Check( DesignDocument.ComputedValue( target, property ) == value );
                Check( image.GetAttribute( "src" ) == "diagram.png" && image.GetAttribute( "alt" ) == "Diagram" );
                Check( image.GetAttribute( "width" ) == "40" && image.GetAttribute( "height" ) == "30" && image.ParentElement?.GetAttribute( "href" ) == "#illustration" );
            }
            Execute( studio, "undo" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        }
        studio.CloseTestSession();
    }

    private void CheckRemoveImageConfirmation()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Images</title></head><body>"
            + "<p id='lead'>Before<img alt='Keep context' src='diagram.png'/>after</p></body></html>";
        CheckContentRemovalConfirmation( source, "Keep context", "image-remove", "StudioRemoveImageDialog", UiText.RibbonRemoveImage, "Beforeafter" );
    }

    private void CheckContentRemovalConfirmation( string source, string marker, string id, string dialogName, string confirm, string remaining )
    {
        var studio = OpenRevisionSource( source );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", marker, 2 );
        var original = code.Text;
        foreach ( var label in new[] { UiText.Cancel, confirm } )
        {
            var command = studio.ExecuteAsync( id );
            WaitForUi( () => studio.OwnedWindows.Any( window => window.Name == dialogName ) || command.IsCompleted );
            var dialog = studio.OwnedWindows.Single( window => window.Name == dialogName );
            var choice = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, label ) );
            choice.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( command );
            var updated = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            Check( label == UiText.Cancel ? updated == original : updated.Contains( remaining, StringComparison.Ordinal ) && !updated.Contains( marker, StringComparison.Ordinal ) );
        }
        Execute( studio, "undo" );
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == original );
        studio.CloseTestSession();
    }

    private void CheckImageWorkflow( string mode )
    {
        var studio = OpenStudio( "edit" );
        var original = LinkBook();
        var baseline = Snapshot( original );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
        PlaceLinkBookCaret( studio, mode, 2 );
        var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        studio.Session.UpdateDraft( other, other.Draft + "<!-- other draft -->" );
        var preceding = other.Draft;
        studio.DialogAnswers.Image = request =>
        {
            Check( !request.Target.Existing && request.CanSet );
            return Task.FromResult<ImageDialogChoice?>( new( new( "", "Initial diagram", 20, 30, "Initial description" ), GuiImageAsset() ) );
        };
        Execute( studio, "insert-image" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        Check( !buffer.Modified && !other.Modified && other.Draft == preceding );
        var imported = buffer.Draft;
        var xml = XDocument.Parse( imported );
        var image = xml.Descendants().Single( element => element.Name.LocalName == "img" );
        var imagePath = Book.ResolvePath( buffer.Path, image.Attribute( "src" )!.Value );
        Check( studio.Session.Project.After!.Resources[ imagePath ].SequenceEqual( GuiImageAsset().Bytes ) );
        if ( mode == "view-code" )
        {
            var code = studio.Views[ BookSide.Revision ].Editors[ buffer.Path ];
            code.Select( code.Text.IndexOf( "<img", StringComparison.Ordinal ) + 1, 0 );
            code.TextArea.Focus();
        }
        else
        {
            var target = studio.EditorHost.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( "studio-design-image-target" ) );
            target.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        }
        studio.DialogAnswers.Image = request =>
        {
            Check( request.Target.Existing && request.Path == imagePath && request.Target.Description == "Initial description" );
            return Task.FromResult<ImageDialogChoice?>( new( new( imagePath, "Changed diagram", 12, 18, "Detailed diagram" ) ) );
        };
        Execute( studio, "insert-image" );
        var changed = buffer.Draft;
        Check( buffer.Modified && changed != imported && buffer.Error is null );
        Execute( studio, "undo" );
        Check( buffer.Draft == imported );
        Execute( studio, "redo" );
        Check( buffer.Draft == changed );
        Execute( studio, "apply-drafts", "view-design" );
        var native = studio.EditorHost.GetVisualDescendants().OfType<Image>().Single( control => AutomationProperties.GetName( control ) == "Changed diagram" );
        WaitForUi( () => native.Source is Bitmap );
        Check( native.MaxWidth == 12 * studio.State.ViewFor( BookSide.Revision, buffer.Path ).Zoom );
        Check( AutomationProperties.GetHelpText( native ) == "Detailed diagram" && Preserved( original, baseline ) );
        studio.CloseTestSession();
    }
}
