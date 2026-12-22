using Avalonia.Automation;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    /// <summary>The pixel size of the replacement cover the cover tests draw: a portrait image unlike any page of the print.</summary>
    private static readonly PixelSize PrintCoverPixels = new( 240, 360 );

    /// <summary>Draws a portrait replacement cover with a title and saves it as a PNG file in a folder with a Cyrillic and a Latin accented name.</summary>
    private string WritePrintCoverImage()
    {
        var folder = Path.Combine( TempDirectory, "Корице ž" );
        Directory.CreateDirectory( folder );
        var path = Path.Combine( folder, "нова корица.png" );
        var cover = new Border
        {
            Width = PrintCoverPixels.Width,
            Height = PrintCoverPixels.Height,
            Background = new LinearGradientBrush
            {
                StartPoint = new( 0, 0, RelativeUnit.Relative ),
                EndPoint = new( 0, 1, RelativeUnit.Relative ),
                GradientStops =
                {
                    new( Colors.SteelBlue, 0 ), new( Colors.MidnightBlue, 1 )
                }
            },
            Child = new TextBlock
            {
                Text = "Нова корица",
                Foreground = Brushes.White,
                FontSize = 24,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        cover.Measure( new Size( PrintCoverPixels.Width, PrintCoverPixels.Height ) );
        cover.Arrange( new Rect( 0, 0, PrintCoverPixels.Width, PrintCoverPixels.Height ) );
        using var bitmap = new RenderTargetBitmap( PrintCoverPixels, new Vector( 96, 96 ) );
        bitmap.Render( cover );
        bitmap.Save( path, PngBitmapEncoderOptions.Default );
        return path;
    }

    // Issue #593 (replacement cover with file and type validation, cover preview and the changed pagination, reset/Cancel
    // round trip, a missing cover): the Book Matter ribbon reveals the cover fields in the inspector; Browse states the
    // picked image, whose preview shows its size and type, and the print gains the cover page; a cancelled picker changes
    // nothing; a typed missing path names its problem, shows no preview and prints the book without the replacement;
    // the cover mode chosen on the ribbon that prints no replacement says so; the field reset and undo are single steps;
    // the book and its draft stay as they were.
    [ AvaloniaFact( DisplayName = "The print cover field picks a replacement cover with its preview, adds the cover page to the print, refuses a missing file and resets and undoes as one step" ) ]
    public void PrintCoverInspector()
    {
        var studio = OpenPrintBook( 4 );
        var revision = Snapshot( studio.Session.Project.After! );
        var panel = studio.PrintSettings;
        Execute( studio, "workspace-print" );
        SelectRibbonPage( studio, StudioRibbonTab.BookMatter );
        Execute( studio, "print-cover" );
        Dispatcher.UIThread.RunJobs();
        var field = panel.FileFieldOf( "coverFile" ) ?? throw new InvalidOperationException( "The cover command did not show the cover file field" );
        Assert.True( panel.ShownCategory == PrintSettingCategory.CoverAndMetadata && field.Browse.IsEnabled && !field.Preview.IsVisible && field.Path.Text == "",
            "The cover command did not reveal an empty cover file field with its Browse button: " + panel.ShownCategory );
        var plain = SettledPrint( studio );

        // A cancelled picker states nothing.
        var before = panel.Profile;
        studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( null );
        Press( field.Browse );
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.Profile == before && field.Path.Text == "" && !field.Preview.IsVisible, "A cancelled cover picker changed the profile or the field" );

        // Browse asks for an image and states the picked file; the preview shows it and the print gains the cover page.
        var image = WritePrintCoverImage();
        string[] offered = [];
        studio.Files.Pick = ( _, patterns ) =>
        {
            offered = [ .. patterns ];
            return Task.FromResult<string?>( image );
        };
        Press( field.Browse );
        Dispatcher.UIThread.RunJobs();
        field = ReadCoverField( panel );
        Assert.True( offered.Contains( "*.png" ) && offered.Contains( "*.jpg" ) && PrintProfiles.Value( panel.Profile, "coverFile" ).Text == image && field.Path.Text == image,
            "Browse did not offer image files or state the picked one: " + string.Join( ", ", offered ) );
        Assert.True( field.Preview is { IsVisible: true, Source: Bitmap { PixelSize: var shown } } && shown == PrintCoverPixels
            && field.Details.Text == UiText.Format( PrintSetupText.PrintCoverPreviewDetails, PrintCoverPixels.Width, PrintCoverPixels.Height, "image/png" )
            && panel.ProblemsOf( "coverFile" ) is null
            && AutomationProperties.GetName( panel.Undo ) == UiText.Format( PrintSetupText.PrintSettingsUndoNamed, UiText.Format( PrintSetupText.PrintSettingsChangeField, PrintSettingText.Label( PrintSettingRegistry.Find( "coverFile" )! ) ) ),
            "The picked cover is not previewed with its size and type: " + field.Details.Text );
        var covered = SettledPrint( studio );
        Assert.True( covered.PageCount == plain.PageCount + 1 && covered.Findings.IsEmpty, $"The replacement cover did not add one page to the print: {plain.PageCount} and {covered.PageCount} pages" );

        // A cover mode chosen on the ribbon that prints no cover says that the named image is not used.
        SetPrintField( studio, "print-cover-mode", PrintSettingValue.Of( "omit" ) );
        var omitted = SettledPrint( studio );
        Assert.True( omitted.PageCount == plain.PageCount && omitted.Findings.Contains( PrintFrontMatter.Message( PrintReplacementCoverUnused.CoverOmitted ) ),
            "The omitted cover still printed the replacement or did not say so: " + string.Join( " | ", omitted.Findings ) );
        Assert.True( panel.UndoChange() && PrintProfiles.Value( panel.Profile, "coverMode" ).Text == "source-existing" && SettledPrint( studio ).PageCount == covered.PageCount,
            "Undo did not return the cover mode that prints the replacement" );

        // A typed path to a missing file names the problem, shows no preview and prints without the replacement.
        // Issue #689 (from #593, asynchronous preview): the readable image typed just before it is still being read when the
        // missing path supersedes it, and that stale read must not bring its preview back.
        var missing = Path.Combine( Path.GetDirectoryName( image )!, "нема.png" );
        panel.FileFieldOf( "coverFile" )!.Path.Text = image + " ";
        panel.FileFieldOf( "coverFile" )!.Path.Text = missing;
        Dispatcher.UIThread.RunJobs();
        field = ReadCoverField( panel );
        var missingPrint = SettledPrint( studio );
        Assert.True( panel.ProblemsOf( "coverFile" ) is { } problem && problem.Contains( PrintReplacementCover.Message( PrintCoverFileProblem.Missing, missing ), StringComparison.Ordinal )
            && !field.Preview.IsVisible && !field.Details.IsVisible,
            "A missing cover file is not reported in the inspector: " + panel.ProblemsOf( "coverFile" ) );
        Assert.True( missingPrint.PageCount == plain.PageCount && missingPrint.Findings.Contains( PrintReplacementCover.Message( PrintCoverFileProblem.Missing, missing ) ),
            "The print with a missing cover file did not fall back or did not say why: " + string.Join( " | ", missingPrint.Findings ) );

        // The field reset clears the file as one step, and undo returns it.
        var named = panel.Profile;
        Press( panel.ResetOf( "coverFile" )! );
        Dispatcher.UIThread.RunJobs();
        Assert.True( !PrintProfiles.States( panel.Profile, "coverFile" ) && panel.FileFieldOf( "coverFile" )!.Path.Text == "" && !panel.FileFieldOf( "coverFile" )!.Preview.IsVisible,
            "The field reset did not clear the cover file" );
        Assert.True( panel.UndoChange() && panel.Profile == named && panel.FileFieldOf( "coverFile" )!.Path.Text == missing, "Undo did not return the reset cover file" );

        // Issue #444: importing a profile shows its embedded cover in the same inspector and print preview.
        const string embeddedName = "Преносива корица.png";
        var portable = PrintProfiles.WithEmbeddedCover( panel.Profile, embeddedName, [ .. File.ReadAllBytes( image ) ] );
        var profileFile = Path.Combine( TempDirectory, "embedded-cover.bpprint" );
        File.WriteAllText( profileFile, PrintProfileFile.Serialize( portable ) );
        studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( profileFile );
        Pump( studio.ImportPrintProfileAsync() );
        var portablePrint = SettledPrint( studio );
        field = panel.FileFieldOf( "coverFile" )!;
        Assert.True( field.Path.Text == "" && field.Preview.IsVisible && panel.StateOf( "coverFile" ) == UiText.Format( PrintSetupText.PrintCoverEmbedded, embeddedName ) &&
               portablePrint.PageCount == covered.PageCount,
            $"Import did not show and print the embedded cover independently of a local file path: {studio.GlobalStatus.Text}, path {field.Path.Text}, preview {field.Preview.IsVisible}, state {panel.StateOf( "coverFile" )}, pages {portablePrint.PageCount}/{covered.PageCount}" );
        Press( panel.ResetOf( "coverFile" )! );
        Assert.True( panel.Profile.EmbeddedCover is null && SettledPrint( studio ).PageCount == plain.PageCount && panel.UndoChange(),
            "The cover field did not reset the portable asset as an undoable edit" );
        Assert.True( panel.Profile == portable && panel.FileFieldOf( "coverFile" )!.Preview.IsVisible, "Undo did not restore the embedded cover and its preview" );

        // Issue #444: the print profile menu can create a portable cover from an ordinary image file.
        studio.Files.Pick = ( title, _ ) => Task.FromResult( title == PrintSetupText.PrintProfileEmbedCover ? image : null );
        studio.PrintProfileChoices().Single( choice => choice.Label == PrintSetupText.PrintProfileEmbedCover ).Run();
        WaitForUi( () => panel.Profile.EmbeddedCover?.Name == Path.GetFileName( image ) );
        Assert.True( panel.Profile.EmbeddedCover!.Bytes.SequenceEqual( File.ReadAllBytes( image ) ) &&
               panel.FileFieldOf( "coverFile" ) is { Path.Text: "", Preview.IsVisible: true } &&
               PrintProfileFile.Restore( studio.State.PrintProfile ) == panel.Profile,
            "The menu did not embed the selected file into the project's profile" );
        Assert.True( panel.UndoChange() && panel.Profile == portable, "Embedding the selected cover was not a single undo step" );

        // Issue #444: a refused embedded asset reveals the cover setting and an explicit reset can be undone.
        ImportPrintProfileFile( studio, "refused-cover.bpprint", """
            {"format":"bookproof-print-profile","version":1,"id":"refused-cover","name":"Refused cover",
             "settings":{"gutter":6},"embeddedCover":{"name":"cover.png","data":"not base64"}}
            """ );
        var refused = panel.Profile;
        panel.Reveal( PrintSettingCategory.PageSetup );
        panel.Findings.List.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.ShownCategory == PrintSettingCategory.CoverAndMetadata && panel.Findings.Captions.SequenceEqual( [ PrintModelText.PrintProfileEmbeddedCoverNotValid ] ) &&
               panel.ResetOf( "coverFile" ) is { IsEnabled: true } && panel.FileFieldOf( "coverFile" ) is { Preview.IsVisible: false },
            "The refused cover did not report its problem or offer a reset while using the usual cover" );
        Press( panel.ResetOf( "coverFile" )! );
        Assert.True( panel.FindingsShown.Count == 0 && PrintProfiles.Value( panel.Profile, "gutter" ).Number == 6m &&
               panel.UndoChange() && panel.Profile == refused,
            "Resetting the refused cover lost an unrelated setting or was not undoable" );

        Assert.True( Preserved( studio.Session.Project.After!, revision ) && studio.Session.Buffers.All( buffer => !buffer.Modified ) && File.Exists( image ),
            "Picking, previewing or printing the replacement cover changed the book, a draft or the image" );
        studio.CloseTestSession();

        return;

        static void Press( Button button ) => button.RaiseEvent( new( Button.ClickEvent ) );
    }

    // Issue #689 (transferred from #593: "the inspector preview reads the image synchronously"): the cover field reads a file
    // off the UI thread, so a check of its preview waits until the field that is shown has read its newest path.
    private static PrintFileField ReadCoverField( PrintSettingsPanel panel )
    {
        Pump( () => panel.FileFieldOf( "coverFile" )!.PreviewLoaded );
        return panel.FileFieldOf( "coverFile" )!;
    }

    /// <summary>Waits for the print of the newest profile and returns it.</summary>
    private static PrintArtifacts SettledPrint( StudioWindow studio )
    {
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
        return studio.PrintPreview.Artifacts ?? throw new InvalidOperationException( "No print was shown: " + studio.PrintPreview.Message );
    }

    // Issue #593 (cover preview captures for owner review): the cover fields of the inspector with a picked replacement
    // cover and its preview are rendered in each application theme beside the print, which opens with that cover.
    internal void CapturePrintCoverPreview( GuiCaptureReport report ) => CapturePrintInspector( report,
        "print-cover-preview",
        studio =>
        {
            Execute( studio, "print-cover" );
            StatePrint( studio, ( "coverFile", PrintSettingValue.Of( WritePrintCoverImage() ) ) );
        },
        studio =>
        {
            studio.PrintSettings.Reveal( PrintSettingCategory.CoverAndMetadata, "coverFile", false );
            Assert.True( ReadCoverField( studio.PrintSettings ).Preview.IsVisible, "The cover preview must be visible in the capture" );
        } );
}
