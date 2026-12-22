using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Avalonia.Media;

namespace Vipl.BookProof.App.Tests;

public sealed partial class SynchronizationChecks
{
    [ GeneratedRegex( "aria-label=\"([^\"]+)\" id=\"page" ) ]
    private static partial Regex PageMarkerLabel();

    /// <summary>The family the final EPUB embeds for its headings in libel-suit-rg.ttf.</summary>
    private const string KantEmbeddedFamily = "Libel Suit Rg";

    /// <summary>Reviewed passages lie on both sides of the midpoint, where the intermediate HTML starts to break down.</summary>
    private static readonly double[] KantReviewShares = [ .25, .75 ];

    /// <summary>One corpus book, after checking that it is the #215 file.</summary>
    private static Book LoadKantBook( string name )
    {
        var path = Path.Combine( KantCorpusDirectory, name );
        var expected = KantCorpus.Single( file => file.Name == name ).Sha256;
        Assert.True( Convert.ToHexStringLower( SHA256.HashData( File.ReadAllBytes( path ) ) ) == expected, $"{name} is not the #215 corpus file" );
        return Task.Run( () => Book.LoadAsync( path ) ).GetAwaiter().GetResult();
    }

    private static void LoadKantSide( StudioWindow studio, BookSide side, Book book )
    {
        var load = studio.LoadBookAsync( side, book );
        PumpCorpus( () => load );
    }

    /// <summary>The comparison's changes in list order with the share of the Original text where each begins.</summary>
    private static ( TextChange Change, double Share )[] KantChanges( StudioWindow studio )
    {
        var comparison = ComparisonEngine.Compare( studio.Session.Project.Before!, studio.Session.Project.After!, new() );
        var length = Math.Max( 1, comparison.Before.Text.Length );
        var positions = comparison.Changes.ToDictionary( change => change.Fingerprint, change => change.BeforeStart / ( double ) length );
        return
        [
            .. Find<ListBox>( studio, "StudioChanges" ).Items
                .OfType<TextChange>()
                .Where( change => positions.ContainsKey( change.Fingerprint ) )
                .Select( change => ( change, positions[ change.Fingerprint ] ) )
        ];
    }

    /// <summary>Marks the changes nearest to each review share Reviewed, verifies each on the shown scan page and returns their fingerprints.</summary>
    private static string[] ReviewKantChanges( StudioWindow studio )
    {
        var changes = KantChanges( studio );
        var list = Find<ListBox>( studio, "StudioChanges" );
        List<string> reviewed = [];
        foreach ( var share in KantReviewShares )
        {
            var ( change, position ) = changes.MinBy( item => Math.Abs( item.Share - share ) );
            Assert.True( Math.Abs( position - share ) < .2, $"No change lies near {share:P0} of the Original: nearest at {position:P0}" );
            SelectChange( list, change );
            Execute( studio, "reviewed" );
            Execute( studio, "verify-pdf" );
            Assert.True( studio.PdfPages.CurrentPdfVerification() is { } proof && proof.Page == studio.Session.Project.PdfPage,
                $"The change at {position:P0} was not verified against the shown scan page: {studio.GlobalStatus.Text}" );

            reviewed.Add( change.Fingerprint );
        }

        Assert.True( reviewed.All( studio.Session.Project.Reviewed.Contains ), "A reviewed corpus change was not recorded" );
        return [ .. reviewed ];
    }

    [ AvaloniaFact( DisplayName = "Kant corpus: the final EPUB opens in Edit Design as one continuous book, renders its embedded heading face and keeps its bytes while scrolled and selected", Skip = KantCorpusMissing, SkipUnless = nameof( HasKantCorpus ) ) ]
    public void KantCorpusFinalEpubOpensInEditDesign()
    {
        var revision = LoadKantBook( KantCorpus[ 3 ].Name );
        var bytes = Snapshot( revision );
        var studio = OpenStudio( "edit" );
        LoadKantSide( studio, BookSide.Revision, revision );
        Execute( studio, "view-design" );
        var blocks = studio.Views[ BookSide.Revision ].DesignBlocks.ToArray();
        var shown = blocks.Select( block => block.Key.Path ).ToHashSet();
        var withContent = revision.Documents
            .Select( document => document.Path )
            .Where( path =>
        {
            using var model = new DesignDocument( revision.GetDocumentSource( path ), revision, path );
            return model.Blocks.Count > 0;
        } )
            .ToArray();
        Assert.True( revision.Documents.Count == 18 && studio.State.ScopeFor( BookSide.Revision, revision ) == BookViewScope.EntireEpub && shown.SetEquals( withContent ),
            $"Design did not show every spine document with content in one book: {shown.Count} of {withContent.Length}" );

        var heading = blocks
            .Select( block => EditableDesignParagraph.DisplayOf( block.Value )?.FontFamily )
            .FirstOrDefault( family => family?.Name == KantEmbeddedFamily );
        Assert.True( heading is not null && FontManager.Current.TryGetGlyphTypeface( new Typeface( heading ), out var face )
            && face.FamilyName == KantEmbeddedFamily,
            "The headings were not rendered with the face the EPUB embeds" );

        foreach ( var share in new[] { .3, .7 } )
        {
            ScrollCorpusPane( studio, BookSide.Revision, share );
            var reading = studio.State.ReadingResources.GetValueOrDefault( BookSide.Revision )!;
            var index = blocks.First( block => block.Key.Path == reading ).Key.Index;
            studio.SelectParagraph( studio.Session.Open( BookSide.Revision, reading ), index );
            Dispatcher.UIThread.RunJobs();
            Assert.True( studio.StyleSelection is { } selected && selected.Path == reading && studio.State.ActivePath == reading,
                $"Selecting a paragraph at {share:P0} of the EPUB did not select it in {reading}: {studio.StyleSelection}" );
        }

        Assert.True( Preserved( studio.Session.Project.After!, bytes ) && !studio.Session.HasDrafts, "Scrolling or selecting changed the EPUB" );
    }

    [ AvaloniaFact( DisplayName = "Kant corpus: reviewing the final EPUB against the intermediate HTML marks and scan-verifies changes on both sides of the midpoint, keeps book tabs and persists the decisions", Skip = KantCorpusMissing, SkipUnless = nameof( HasKantCorpus ) ) ]
    public void KantCorpusReviewVerifiesChangesInScan()
    {
        var ( studio, original, revision, _ ) = OpenKantCorpusWithScan( KantCorpus[ 0 ].Name );
        var ( originalBytes, revisionBytes ) = ( Snapshot( original ), Snapshot( revision ) );
        Execute( studio, "mode-compare", "three-way", "sync-manual" );
        Assert.True( studio.DocumentTabs.Items.OfType<TabItem>().All( tab => tab.Tag is BookSide ),
            "Compare opened the EPUB's internal XHTML documents as tabs" );

        var reviewed = ReviewKantChanges( studio );
        var verified = studio.Session.Project.PdfVerifications.Select( proof => proof.Fingerprint ).ToHashSet();
        ReopenProject( studio, "kant-review.bookproof" );
        Assert.True( reviewed.All( studio.Session.Project.Reviewed.Contains ) && verified.SetEquals( studio.Session.Project.PdfVerifications.Select( proof => proof.Fingerprint ) ),
            "The review decisions or scan verifications did not survive reopening the project" );
        Assert.True( Preserved( studio.Session.Project.Before!, originalBytes ) && Preserved( studio.Session.Project.After!, revisionBytes ),
            "Reviewing changed the intermediate HTML or the EPUB" );
    }

    [ AvaloniaFact( DisplayName = "Kant corpus: the earlier correction stage from the noisy OCR HTML to the intermediate HTML has changes on both sides of its midpoint and leaves both texts", Skip = KantCorpusMissing, SkipUnless = nameof( HasKantCorpus ) ) ]
    public void KantCorpusEarlierCorrectionStageFromNoisyOcrHtml()
    {
        // A revision is always an EPUB, so the correction stage between the two HTML files is compared without the workspace.
        var noisy = LoadKantBook( KantCorpus[ 1 ].Name );
        var intermediate = LoadKantBook( KantCorpus[ 0 ].Name );
        var ( noisyBytes, intermediateBytes ) = ( Snapshot( noisy ), Snapshot( intermediate ) );
        var comparison = ComparisonEngine.Compare( noisy, intermediate, new() );
        var length = ( double ) comparison.Before.Text.Length;
        var shares = comparison.Changes.Select( change => change.BeforeStart / length ).ToArray();
        Console.WriteLine( $"  Kant corpus: noisy OCR → intermediate HTML has {shares.Length} changes, {shares.Count( share => share < .5 )} before the midpoint" );
        Assert.True( KantReviewShares.All( target => shares.Any( share => Math.Abs( share - target ) < .05 ) ),
            "The correction stage had no changes near both review shares" );
        Assert.True( Preserved( noisy, noisyBytes ) && Preserved( intermediate, intermediateBytes ), "Comparing the correction stage changed either HTML" );
    }

    [ AvaloniaFact( DisplayName = "Kant corpus: an EPUB text edit and a font picked in Design survive Code and back, export and reopening, beside the embedded face", Skip = KantCorpusMissing, SkipUnless = nameof( HasKantCorpus ) ) ]
    public void KantCorpusEpubTextEdit()
    {
        var revision = LoadKantBook( KantCorpus[ 3 ].Name );
        var studio = OpenStudio( "edit" );
        LoadKantSide( studio, BookSide.Revision, revision );
        const string path = "uvod.xhtml";
        const string word = "Volja";
        const string edited = "Volja (ispravljeno)";
        var code = PlaceCodeCaret( studio, BookSide.Revision, path, "<p>" + word, "<p>".Length );
        code.Document.Replace( code.CaretOffset, word.Length, edited );
        Execute( studio, "apply-drafts", "view-design" );
        var paragraph = studio.Views[ BookSide.Revision ].DesignBlocks
            .Where( block => block.Key.Path == path )
            .Select( block => block.Value )
            .OfType<EditableDesignParagraph>()
            .First( block => string.Concat( block.Display.Inlines!.OfType<Run>().Select( run => run.Text ) ).StartsWith( edited, StringComparison.Ordinal ) );
        paragraph.Display.Focus();
        paragraph.Display.SelectionStart = 0;
        paragraph.Display.SelectionEnd = word.Length;
        Find<ComboBox>( studio, "StudioFontFamily" ).SelectedItem = new FontChoice( CssFontFamilies.Monospace, FontSource.Generic );
        PumpCommand( studio );
        Dispatcher.UIThread.RunJobs();
        Execute( studio, "view-code", "view-design" );

        var export = Path.Combine( TempDirectory, "kant-edited.epub" );
        var exporting = studio.ExportRevisionToAsync( export );
        PumpCorpus( () => exporting );
        var reopened = Completed( Book.LoadAsync( export ) );
        var source = reopened.GetDocumentSource( path );
        var span = WordSpan( source, word );
        Assert.True( source.Contains( "(ispravljeno)", StringComparison.Ordinal ) && span.Attribute( "class" )?.Value.StartsWith( "bp-d-", StringComparison.Ordinal ) == true
            && reopened.StylesheetPaths.Any( sheet => Book.Decode( reopened.Resources[ sheet ] ).Contains( "font-family: monospace;", StringComparison.Ordinal ) ),
            "The exported EPUB lost the text edit or the picked font" );
        Assert.True( reopened.Resources[ "libel-suit-rg.ttf" ].SequenceEqual( revision.Resources[ "libel-suit-rg.ttf" ] )
            && Book.Decode( reopened.Resources[ "style.css" ] ).Contains( KantEmbeddedFamily, StringComparison.Ordinal ),
            "Exporting changed the embedded face or its declaration" );
    }

    // Issue #215: on the Kant corpus the physical scan page, the EPUB's printed page label and its spine location are
    // distinct, and three-way review keeps them apart.
    [ AvaloniaFact( DisplayName = "Kant corpus: three-way review keeps the scan's physical page, the EPUB's printed page label and its spine location apart", Skip = KantCorpusMissing, SkipUnless = nameof( HasKantCorpus ) ) ]
    public void KantCorpusThreeWayReviewKeepsScanPhysicalPage()
    {
        var ( studio, _, revision, scan ) = OpenKantCorpusWithScan( KantCorpus[ 0 ].Name );
        Execute( studio, "mode-compare", "three-way", "sync-pdf-revision", "sync-locked" );
        ScrollCorpusPane( studio, BookSide.Revision, .3 );
        var path = studio.State.ReadingResources[ BookSide.Revision ];
        var reading = studio.State.ViewFor( BookSide.Revision, path ).Reading!.Location;
        var physical = studio.Session.Project.PdfPage;
        var passage = BlockText( revision, reading );
        var source = revision.GetDocumentSource( path );
        var label = PageMarkerLabel().Matches( source )
            .Select( match => match.Groups[ 1 ].Value )
            .FirstOrDefault();
        var found = ScanPageShare( scan, physical, passage );
        Console.WriteLine( $"  Kant corpus: EPUB {path} block {reading.BlockIndex} (printed pages from {label}) → scan page {physical}, {found:P0}" );
        Assert.True( found >= KantCorpusPageShare && label is not null && label != physical.ToString( CultureInfo.InvariantCulture ) && path != revision.Documents[ 0 ].Path,
            $"The EPUB location, printed page and scan page were not distinct or did not match: {path}, {label}, scan {physical}, {found:P0} · {studio.GlobalStatus.Text}" );
    }

    [ AvaloniaFact( DisplayName = "Kant corpus: switching the interface language with the corpus open keeps the comparison, the books' bytes and the EPUB's declared language", Skip = KantCorpusMissing, SkipUnless = nameof( HasKantCorpus ) ) ]
    public void KantCorpusSwitchingInterfaceLanguage()
    {
        WithInterfaceLanguageRestored( () =>
        {
            var ( studio, original, revision ) = OpenKantCorpus( KantCorpus[ 0 ].Name );
            Execute( studio, "mode-compare" );
            var ( originalBytes, revisionBytes ) = ( Snapshot( original ), Snapshot( revision ) );
            var changes = KantChanges( studio ).Length;
            Execute( studio, "interface-language-serbian" );
            var translated = studio.Successor!;
            Pump( translated.AdoptionTask );
            Assert.True( ReferenceEquals( translated.Session, studio.Session ) && KantChanges( translated ).Length == changes && Preserved( original, originalBytes ) && Preserved( revision, revisionBytes )
                && Book.Decode( revision.Resources[ "metadata.opf" ] ).Contains( "<dc:language>en</dc:language>", StringComparison.Ordinal ),
                "The interface language change altered the corpus comparison, its bytes or the EPUB's language" );
            Execute( translated, "interface-language-english" );
            var english = translated.Successor!;
            Pump( english.AdoptionTask );
            english.CloseTestSession();
        } );
    }
}
