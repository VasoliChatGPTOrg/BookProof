using PeachDrawing.PDF;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Print.Localization;
using Vipl.BookProof.PrintModel.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;
// The replacement cover, its validation and the output metadata a PDF carries (#593), the follow-up of #457: a local
// image printed in place of the cover without entering the book, and every output field either read back from the PDF
// or reported as not written.
public sealed partial class CoreSuite
{
    /// <summary>A 24 × 40 pixel PNG, whose size names it among the images of a PDF.</summary>
    private const string PrintCoverPng = "iVBORw0KGgoAAAANSUhEUgAAABgAAAAoCAIAAABrb60CAAAAKUlEQVR42mM4oWFDFcQwatCoQaMGjRo0atCoQaMGjRo0atCoQaMGwRAAlIVlPUbROywAAAAASUVORK5CYII=";
    /// <summary>The metadata of the #457 book with sort names, a Calibre rating and a licence, as EPUB 3 and Calibre write them.</summary>
    private static readonly string PrintCoverMetadata = PrintMatterMetadata.Replace( "<dc:title>", "<dc:title id='t'>" ).Replace( "<dc:creator>Петар", "<dc:creator id='a1'>Петар" ).Replace( "<dc:creator>Ana", "<dc:creator id='a2'>Ana" ) + "<meta refines='#t' property='file-as'>Štampa, korice</meta><meta refines='#a1' property='file-as'>Петровић, Петар</meta><meta refines='#a2' property='file-as'>Anić, Ana</meta>" + "<meta name='calibre:rating' content='9'/><dc:rights>CC BY-SA 4.0 — © 2026 Издавач</dc:rights>";
    private static readonly XNamespace PrintXmpRdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private static readonly XNamespace PrintXmpDublinCore = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace PrintXmpBasic = "http://ns.adobe.com/xap/1.0/";
    private static readonly XNamespace PrintXmpCalibre = "http://calibre-ebook.com/xmp-namespace";
    // Issue #593 ("coverFile/coverAspect/preferSourceCover including valid local source/replacement/generated/omit
    // modes"; "file/type validation"; "missing cover"; "test Unicode"): a readable image at a Unicode path is read
    // whole; a relative path, a missing file, a file that is no image and a file over the limit are refused with the
    // reason the print and the inspector both give, and the inspector's check reads no more than the signature.
    [ Fact( DisplayName = "A replacement cover image is read from an absolute Unicode path and refused, with its reason, when the path is relative, missing, no image or too large" ) ]
    public async Task ReplacementCover()
    {
        var folder = Directory.CreateTempSubdirectory( "bookproof-cover" ).FullName;
        try
        {
            var ( image, text, missing ) = await CoverFilesAsync( folder );
            var cover = PrintReplacementCover.Load( image, out var problem );
            Assert.True( problem is null
                && cover is { MediaType: "image/png" }
                && cover.Path == image
                && cover.Bytes.AsSpan().SequenceEqual( Convert.FromBase64String( PrintCoverPng ) )
                && cover.DataAddress == "data:image/png;base64," + PrintCoverPng
                && PrintReplacementCover.Inspect( image ) is null,
                "A PNG at a Unicode path was not read whole" );
            ( string Path, PrintCoverFileProblem Problem )[] refused = [ ( "korice.png", PrintCoverFileProblem.NotAbsolute ), ( missing, PrintCoverFileProblem.Missing ), ( text, PrintCoverFileProblem.NotAnImage ) ];
            foreach ( var ( path, expected ) in refused )
            {
                Assert.True( PrintReplacementCover.Load( path, out var reason ) is null
                    && reason == expected
                    && PrintReplacementCover.Inspect( path ) == expected
                    && PrintReplacementCover.Message( expected, path ).Contains( path, StringComparison.Ordinal ),
                    $"The file {path} was not refused as {expected}: {reason}" );
            }

            var large = Path.Combine( folder, "velika.png" );
            await using ( var stream = File.Create( large ) )
            {
                stream.Write( Convert.FromBase64String( PrintCoverPng ) );
                stream.SetLength( PrintReplacementCover.MaximumBytes + 1 );
            }

            Assert.True( PrintReplacementCover.Inspect( large ) == PrintCoverFileProblem.TooLarge
                && PrintReplacementCover.Load( large, out var tooLarge ) is null
                && tooLarge == PrintCoverFileProblem.TooLarge, "A file over the replacement cover limit was read" );
            File.Delete( large );
        }
        finally
        {
            Directory.Delete( folder, true );
        }
    }

    // Issue #593 ("source/replacement/generated/omit modes"; "preview cover and changed pagination"; "missing cover";
    // "must not be written into the canonical EPUB"): the replacement opens a book without a cover page as one more
    // page, replaces the book's own cover page only when the profile does not prefer it, is reported as unused where a
    // mode prints no cover, and a file that cannot be read leaves the book's cover; coverAspect fits or fills the image
    // on exactly one page, the metadata page follows the replacement, and the book keeps every byte.
    [ Fact( DisplayName = "A print opens with the replacement cover as the cover mode and the source preference say, on one page, and never changes the book" ) ]
    public async Task CoverMode()
    {
        var folder = Directory.CreateTempSubdirectory( "bookproof-cover" ).FullName;
        try
        {
            var ( image, text, missing ) = await CoverFilesAsync( folder );
            var ( withCover, coverless ) = await CoverBooksAsync();
            var before = ResourceBytes( withCover );
            var coverlessBefore = ResourceBytes( coverless );
            var source = PrintPageTexts( ( await PrintCoverBook( withCover ) ).Layout );
            var plain = PrintPageTexts( ( await PrintCoverBook( coverless ) ).Layout );
            var opened = await PrintCoverBook( coverless, ( "coverFile", image ) );
            Assert.True( PrintPageTexts( opened.Layout ) is [ { Length: 0 }, .. var rest ]
                && rest.SequenceEqual( plain )
                && DrawsCover( opened )
                && !Unused( opened ),
                "A book without a cover page did not open with the replacement on exactly one page: " + string.Join( " | ", PrintPageTexts( opened.Layout ) ) );
            var preferred = await PrintCoverBook( withCover, ( "coverFile", image ) );
            Assert.True( PrintPageTexts( preferred.Layout ).SequenceEqual( source )
                && !DrawsCover( preferred )
                && Messages( preferred, PrintFindingKind.ReplacementCoverNotUsed ).SequenceEqual( [ PrintModelText.PrintReplacementCoverSourcePreferred ] ), "The book's own preferred cover was not printed with the unused replacement reported" );
            var replaced = await PrintCoverBook( withCover, ( "coverFile", image ), ( "preferSourceCover", false ) );
            var filled = await PrintCoverBook( withCover, ( "coverFile", image ), ( "preferSourceCover", false ), ( "coverAspect", false ) );
            Assert.True( PrintPageTexts( replaced.Layout ).SequenceEqual( source )
                && PrintPageTexts( filled.Layout ).SequenceEqual( source )
                && DrawsCover( replaced )
                && DrawsCover( filled )
                && !Unused( replaced )
                && !replaced.Pdf.SequenceEqual( filled.Pdf ),
                "The replacement did not take the place of the book's cover page, or fitting and filling it printed the same" );
            var titled = PrintPageTexts( ( await PrintCoverBook( coverless, ( "coverFile", image ), ( "metaPage", true ) ) ).Layout );
            Assert.True( titled.Length == plain.Length + 2
                && titled[ 0 ].Length == 0
                && titled[ 1 ].StartsWith( "Štampa i „korice“", StringComparison.Ordinal )
                && titled[ 2 .. ].SequenceEqual( plain ),
                "The metadata page does not follow the replacement cover: " + string.Join( " | ", titled ) );
            foreach ( var ( mode, reason ) in new[]
            {
                ( "omit", PrintModelText.PrintReplacementCoverOmitted ),
                ( "generated-title-page", PrintModelText.PrintReplacementCoverTitlePageGenerated )
            }

            )
            {
                var coverlessMode = await PrintCoverBook( withCover, ( "coverMode", mode ), ( "coverFile", missing ), ( "preferSourceCover", false ) );
                Assert.True( Messages( coverlessMode, PrintFindingKind.ReplacementCoverNotUsed ).SequenceEqual( [ reason ] )
                    && Messages( coverlessMode, PrintFindingKind.ReplacementCoverNotReadable ).Length == 0
                    && !DrawsCover( coverlessMode ),
                    $"The mode {mode} read the replacement or did not report it as unused" );
            }

            foreach ( var ( path, problem ) in new[]
            {
                ( missing, PrintCoverFileProblem.Missing ),
                ( text, PrintCoverFileProblem.NotAnImage )
            }

            )
            {
                var kept = await PrintCoverBook( withCover, ( "coverFile", path ), ( "preferSourceCover", false ) );
                Assert.True( PrintPageTexts( kept.Layout ).SequenceEqual( source )
                    && !DrawsCover( kept )
                    && Messages( kept, PrintFindingKind.ReplacementCoverNotReadable ).SequenceEqual( [ PrintReplacementCover.Message( problem, path ) ] ),
                    $"A cover file that is {problem} did not leave the book's own cover with its reason" );
            }

            Assert.True( PrintLeftBook( withCover, before )
                && PrintLeftBook( coverless, coverlessBefore )
                && withCover.Resources.Keys.All( path => !path.EndsWith( "нова корица.png", StringComparison.Ordinal ) ), "Printing with a replacement cover changed the book or added the image to it" );
        }
        finally
        {
            Directory.Delete( folder, true );
        }
    }

    // Issue #689 (transferred #593 open point "the running header can still print on the cover page"; #590 "blank pages"):
    // the cover page that opens a print, the book's own or the replacement, carries no header or footer even where a
    // blank variant of the page map gives picture-only pages running text, keeps its label in the numbering, and the
    // page after it carries the running text as before. A print that omits the cover has no cover page to spare.
    [ Fact( DisplayName = "The cover page that opens a print carries no running text under any page map variant and keeps its label" ) ]
    public async Task CoverRunningText()
    {
        var folder = Directory.CreateTempSubdirectory( "bookproof-cover" ).FullName;
        try
        {
            var ( image, _, _ ) = await CoverFilesAsync( folder );
            var ( withCover, coverless ) = await CoverBooksAsync();
            var before = ResourceBytes( withCover );
            ( string Key, object Value )[] running = [ ( "header", "custom" ), ( "headerText", "{title}" ), ( "footer", "custom" ), ( "footerText", "{page}" ), ( "pageMap", "blank footer = — {page} —" ) ];
            var own = await PrintCoverBook( withCover, running );
            var replaced = await PrintCoverBook( coverless, [ .. running, ( "coverFile", image ) ] );
            foreach ( var ( name, output ) in new[] { ( "book's own cover", own ), ( "replacement cover", replaced ) } )
            {
                var pages = output.Layout.Pages;
                Assert.True( pages[ 0 ] is { TextRuns.IsEmpty: true, Running: { Label: "1", Header: "", Footer: "" } }
                    && RunningPdfPages( output )[ 0 ].Trim().Length == 0
                    && pages[ 1 ].Running is { Label: "2", Header: "Štampa i „korice“", Footer: "2" },
                    $"The {name} carried running text or lost its label: " + RunningCarried( pages.Select( page => page.Running ) ) );
            }

            var omitted = ( await PrintCoverBook( withCover, [ .. running, ( "coverMode", "omit" ) ] ) ).Layout.Pages;
            Assert.True( omitted[ 0 ].Running is { Label: "1", Header: "Štampa i „korice“", Footer: "1" },
                "A print without its cover page lost the running text of its first page: " + RunningCarried( omitted.Select( page => page.Running ) ) );
            Assert.True( PrintLeftBook( withCover, before ), "Printing the running text around the cover changed the book" );
        }
        finally
        {
            Directory.Delete( folder, true );
        }
    }

    // Issue #593 ("complete output metadata mapping (publication date, sort/rating fields where applicable or explicit
    // unsupported diagnostics)"; "preserve license/metadata and output mapping"; "test Unicode, license ... PDF
    // fields"): the PDF read back states the title, author, description, tags and language in its document information,
    // and publisher, language, ISBN, date, tags, licence, rating, series and sort names in its XMP metadata, Unicode
    // intact and dated by the publication date; PDF/A drops only Calibre's fields and says so; an undated output, a date
    // that is none and a rating out of range are findings, and the book's metadata is unchanged.
    [ Fact( DisplayName = "The PDF states every output metadata field it has a place for, read back from the file, and each one it cannot state is a finding" ) ]
    public async Task PdfMetadata()
    {
        var withCover = await PrintMatterBook( PrintCoverMetadata, PrintMatterCover, "<h1>Prva glava</h1><p>" + PrintLatinParagraph + "</p>" );
        var canonical = withCover.Metadata.ToArray();
        var plain = await PrintCoverBook( withCover, ( "metaPublisher", "Издавач „Ћирилица“" ), ( "metaRating", "4.5" ) );
        var info = PdfPageSource.Open( [ .. plain.Pdf ] ).GetMetadata();
        Assert.True( info is { Title: "Štampa i „korice“", Author: "Петар Петровић, Ana Anić", Subject: "Opis — knjige.", Keywords: "proza, ogled", Language: "sr-Latn" }, "The document information read back is not the output metadata: " + info );
        var xmp = PrintXmp( plain.Pdf ) ?? throw new CheckFailedException( "The PDF has no XMP metadata" );
        Assert.True( Items( xmp, PrintXmpDublinCore + "publisher" ).SequenceEqual( [ "Издавач „Ћирилица“" ] )
            && Items( xmp, PrintXmpDublinCore + "language" ).SequenceEqual( [ "sr-Latn" ] )
            && Value( xmp, PrintXmpDublinCore + "identifier" ) == "urn:isbn:9788652100001"
            && Items( xmp, PrintXmpDublinCore + "date" ).SequenceEqual( [ "2026-05-01" ] )
            && Items( xmp, PrintXmpDublinCore + "subject" ).SequenceEqual( [ "proza", "ogled" ] )
            && Items( xmp, PrintXmpDublinCore + "rights" ).SequenceEqual( [ "CC BY-SA 4.0 — © 2026 Издавач" ] )
            && Value( xmp, PrintXmpBasic + "Rating" ) == "4.5"
            && Value( xmp, PrintXmpBasic + "CreateDate" ) == "2026-05-01T00:00:00+00:00"
            && Value( xmp, PrintXmpCalibre + "title_sort" ) == "Štampa, korice"
            && Value( xmp, PrintXmpCalibre + "author_sort" ) == "Петровић, Петар & Anić, Ana"
            && xmp.Descendants( PrintXmpCalibre + "series" ).Single().Elements().Select( element => element.Value ).SequenceEqual( [ "Edicija", "3" ] )
            && Messages( plain, PrintFindingKind.OutputMetadataNotWritten ).Length == 0
            && Messages( plain, PrintFindingKind.OutputMetadataNotValid ).Length == 0,
            "The XMP metadata read back does not carry the output metadata: " + xmp );
        var archival = await PrintCoverBook( withCover, ( "pdfFormat", "pdf-a-2b" ) );
        var archivalXmp = PrintXmp( archival.Pdf )!;
        Assert.True( archivalXmp.Descendants().All( element => element.Name.Namespace != PrintXmpCalibre )
            && Value( archivalXmp, PrintXmpBasic + "Rating" ) == "4.5"
            && Items( archivalXmp, PrintXmpDublinCore + "rights" ).Length == 1
            && Messages( archival, PrintFindingKind.OutputMetadataNotWritten ).SequenceEqual( [ ErrorText.Format( PrintText.PrintMetadataNotInPdfA, "metaSeries, metaSeriesIndex, metaTitleSort, metaAuthorSort" ) ] ),
            "PDF/A did not leave out exactly Calibre's fields with a finding: " + archivalXmp );
        var undated = await PrintCoverBook( withCover, ( "metaPublicationDate", "maj 2026." ), ( "metaRating", "6" ) );
        Assert.True( PrintXmp( undated.Pdf ) is null
            && !PdfHoldsText( undated.Pdf, "/CreationDate" )
            && Messages( undated, PrintFindingKind.OutputMetadataNotValid ).SequenceEqual( [ ErrorText.Format( PrintModelText.PrintPublicationDateNotValid, "maj 2026." ), ErrorText.Format( PrintModelText.PrintRatingNotValid, "6", PrintOutputMetadata.MaximumRating ) ] )
            && Messages( undated, PrintFindingKind.OutputMetadataNotWritten ).SequenceEqual( [ ErrorText.Format( PrintText.PrintMetadataNeedsPublicationDate, "metaPublisher, metaISBN, metaSeries, metaSeriesIndex, metaTitleSort, metaAuthorSort, dc:rights" ) ] ),
            "An undated output stated a date, or its unwritten fields and invalid values were not findings" );
        Assert.True( plain.Pdf.SequenceEqual( ( await PrintCoverBook( withCover, ( "metaPublisher", "Издавач „Ћирилица“" ), ( "metaRating", "4.5" ) ) ).Pdf )
            && withCover.Metadata.SequenceEqual( canonical ), "The dated PDF differs between two prints, or printing changed the book's metadata" );
    }

    // Issue #593 ("sort/rating fields"; "test Unicode, license"): the sort names and the rating inherit from EPUB 2
    // file-as attributes, EPUB 3 refinements and Calibre's rating, only when every author states one, and a profile's
    // override replaces them; dates of each precision parse to the XMP form and others do not.
    [ Fact( DisplayName = "Sort names, the rating and the licence inherit from EPUB 2, EPUB 3 and Calibre metadata, and publication dates of each precision are read" ) ]
    public async Task InheritedMetadata()
    {
        var withCover = await PrintMatterBook( PrintCoverMetadata, PrintMatterCover, "<h1>Prva glava</h1><p>" + PrintLatinParagraph + "</p>" );
        var epub3 = PrintOutputMetadata.Read( PrintProfileStating(), BookSnapshot.Capture( withCover, ct: TestContext.Current.CancellationToken ).Metadata, "knjiga.epub" );
        Assert.True( epub3 is { TitleSort: "Štampa, korice", AuthorSort: "Петровић, Петар & Anić, Ana", Rating: "4.5", Rights: "CC BY-SA 4.0 — © 2026 Издавач", Stars: 4.5m, RatingNotValid: false }
            && epub3.Published == new PrintPublicationDate( new( 2026, 5, 1, 0, 0, 0, TimeSpan.Zero ), "2026-05-01" ),
            "The EPUB 3 and Calibre metadata was not inherited: " + epub3 );
        MetadataItem[] epub2 = [ new( "creator", "Ana Anić", "file-as=Anić, Ana; role=aut" ), new( "creator", "Петар Петровић", "role=aut" ), new( "meta", "", "name=calibre:title_sort; content=Sort, title", "calibre:title_sort" ) ];
        var partial = PrintOutputMetadata.Read( PrintProfileStating(), [ .. epub2 ], "knjiga.epub" );
        var stated = PrintOutputMetadata.Read( PrintProfileStating( ( "metaAuthorSort", "Змај, Јован Јовановић" ), ( "metaTitleSort", "Наслов" ), ( "metaRating", "0" ) ), [ .. epub2 ], "knjiga.epub" );
        Assert.True( partial is { AuthorSort: "", TitleSort: "Sort, title", Rating: "" }
            && stated is { AuthorSort: "Змај, Јован Јовановић", TitleSort: "Наслов", Stars: 0m }
            && stated.Overridden.SequenceEqual( [ "metaAuthorSort", "metaTitleSort", "metaRating" ] )
            && PrintOutputMetadata.Read( PrintProfileStating(), [ epub2[ 0 ] ], "knjiga.epub" ).AuthorSort == "Anić, Ana",
            "Sort names were inherited where an author states none, or the profile's sort names and rating did not override" );
        ( string Text, string? Xmp )[] dates = [ ( "2026", "2026" ),
            ( "2026-05", "2026-05" ),
            ( " 2026-05-01 ", "2026-05-01" ),
            ( "2026-05-01T10:30:00+02:00", "2026-05-01T10:30:00+02:00" ),
            ( "1. 5. 2026.", null ),
            ( "2026-13-01", null ),
            ( "", null ) ];
        foreach ( var ( date, expected ) in dates )
        {
            Assert.True( PrintPublicationDate.Parse( date )?.Xmp == expected, $"The date “{date}” was not read as {expected}" );
        }

        Assert.True( PrintOutputMetadata.IsRating( "5" )
            && PrintOutputMetadata.IsRating( "2.5" )
            && !PrintOutputMetadata.IsRating( "5.5" )
            && !PrintOutputMetadata.IsRating( "-1" )
            && !PrintOutputMetadata.IsRating( "četiri" ), "A rating outside 0 to 5 stars was accepted, or one inside refused" );
    }

    // Issue #444 (typed profile assets, round-trip, precedence and source untouched): a profile carrying its own image
    // can be transferred and rendered without the original file, while an explicit path still takes precedence.
    [ Fact( DisplayName = "An embedded print-profile cover survives transfer and renders without reading a local cover file" ) ]
    public async Task EmbeddedCover()
    {
        var folder = Directory.CreateTempSubdirectory( "bookproof-cover" ).FullName;
        try
        {
            var missing = Path.Combine( folder, "nema.png" );
            var coverless = await PrintMatterBook( PrintCoverMetadata, "<h1>Uvod</h1><p>Tekst uvoda.</p>", "<h1>Prva glava</h1><p>" + PrintLatinParagraph + "</p>" );
            const string name = "Корице.png";
            var before = ResourceBytes( coverless );
            var imageBytes = Convert.FromBase64String( PrintCoverPng );
            var profile = PrintProfiles.WithEmbeddedCover( PrintProfileStating(), name, [ .. imageBytes ] );
            var restored = PrintProfileFile.Parse( PrintProfileFile.Serialize( profile ) );
            Assert.True( restored == profile
                && restored.EmbeddedCover is { Name: name, MediaType: "image/png" }
                && PrintProfiles.Holds( restored, PrintFrontMatter.CoverFileKey ), "The embedded cover did not round-trip as a typed asset" );
            var output = await PrintOnA6( coverless, restored );
            var explicitPath = PrintProfiles.Set( restored, PrintFrontMatter.CoverFileKey, PrintSettingValue.Of( missing ) );
            var refused = await PrintOnA6( coverless, explicitPath );
            Assert.True( DrawsCover( output )
                && !DrawsCover( refused )
                && Messages( refused, PrintFindingKind.ReplacementCoverNotReadable ).SequenceEqual( [ PrintReplacementCover.Message( PrintCoverFileProblem.Missing, missing ) ] ), "The portable cover did not reach the PDF or an explicit path failed to take precedence" );
            // Issue #444: a truncated image can round-trip by signature but must never replace the book's cover.
            var truncated = PrintProfiles.WithEmbeddedCover( PrintProfileStating(), name, [ .. imageBytes.AsSpan( 0, 8 ) ] );
            var fallback = await PrintOnA6( coverless, truncated );
            Assert.True( !DrawsCover( fallback )
                && Messages( fallback, PrintFindingKind.ReplacementCoverNotReadable ).SequenceEqual( [ PrintReplacementCover.Message( PrintCoverFileProblem.Unreadable, name ) ] ), "Print did not refuse the truncated embedded cover and report its fallback" );
            var reset = PrintProfiles.Reset( restored, PrintSettingCategory.CoverAndMetadata );
            Assert.True( reset.EmbeddedCover is null
                && !PrintProfiles.Holds( reset, PrintFrontMatter.CoverFileKey )
                && PrintLeftBook( coverless, before ), "Reset retained the embedded cover, or printing changed the source EPUB" );
        }
        finally
        {
            Directory.Delete( folder, true );
        }
    }

    // Issue #593 ("reset/cancel/profile roundtrip"; "file/type validation"; "test Unicode"): the cover and metadata
    // settings survive a profile file and a category reset returns them to inheriting, and the inspector's own line
    // under a stated file, date and rating gives the reason the print would give, without reading the image whole.
    [ Fact( DisplayName = "The cover and metadata settings survive a profile file round trip and a reset, and the inspector names a cover file, date or rating the print cannot use" ) ]
    public async Task ProfileTransfer()
    {
        var folder = Directory.CreateTempSubdirectory( "bookproof-cover" ).FullName;
        try
        {
            var ( image, text, missing ) = await CoverFilesAsync( folder );
            var profile = PrintProfileStating( ( "coverFile", image ),
                ( "coverAspect", false ),
                ( "preferSourceCover", false ),
                ( "coverMode", "source-existing" ),
                ( "metaAuthorSort", "Петровић, Петар" ),
                ( "metaTitleSort", "Štampa" ),
                ( "metaRating", "3.5" ),
                ( "metaPublicationDate", "2026-05" ) );
            var restored = PrintProfileFile.Parse( PrintProfileFile.Serialize( profile ) );
            Assert.True( PrintFrontMatter.SettingKeys.Concat( PrintOutputMetadata.SettingKeys ).All( key => PrintProfiles.Value( restored, key ) == PrintProfiles.Value( profile, key ) )
                && PrintProfiles.Value( restored, "coverFile" ).Text == image
                && restored.RefusedSettings.Count == 0,
                "The cover and metadata settings did not survive a profile file" );
            var reset = PrintProfiles.Reset( restored, PrintSettingCategory.CoverAndMetadata );
            Assert.True( PrintFrontMatter.SettingKeys.Concat( PrintOutputMetadata.SettingKeys ).All( key => !PrintProfiles.States( reset, key ) )
                && PrintFrontMatter.Read( reset, PrintOutputMetadata.Read( reset, [], "x" ) ) is { CoverFile: "", PrefersSourceCover: true, PreservesCoverAspect: true },
                "Resetting the cover and metadata category left a setting stated" );
            Assert.True( Problems( profile, "coverFile" ).Length == 0
                && Problems( profile, "metaRating" ).Length == 0
                && Problems( profile, "metaPublicationDate" ).Length == 0
                && Problems( PrintProfileStating( ( "coverFile", missing ) ), "coverFile" ).SequenceEqual( [ PrintReplacementCover.Message( PrintCoverFileProblem.Missing, missing ) ] )
                && Problems( PrintProfileStating( ( "coverFile", text ) ), "coverFile" ).SequenceEqual( [ PrintReplacementCover.Message( PrintCoverFileProblem.NotAnImage, text ) ] )
                && Problems( PrintProfileStating( ( "metaPublicationDate", "sutra" ) ), "metaPublicationDate" ).SequenceEqual( [ ErrorText.Format( PrintModelText.PrintPublicationDateNotValid, "sutra" ) ] )
                && Problems( PrintProfileStating( ( "metaRating", "10" ) ), "metaRating" ).SequenceEqual( [ ErrorText.Format( PrintModelText.PrintRatingNotValid, "10", PrintOutputMetadata.MaximumRating ) ] ),
                "The inspector does not name the cover file, date or rating the print cannot use" );
            return;
            static string[] Problems( PrintProfile stated, string key ) => [ .. PrintSettingStatuses.Of( stated, PrintSettingRegistry.Find( key )!, PrintAuthorStyle.None ).Problems ];
        }
        finally
        {
            Directory.Delete( folder, true );
        }
    }

    private static Task<PrintOutput> PrintCoverBook( Book source, params ( string Key, object Value )[] values ) => PrintOnA6( source, PrintProfileStating( values ) );
    // The replacement is the only image of its size, so its width and height in the PDF name it.
    private static bool DrawsCover( PrintOutput output ) => PdfHoldsText( output.Pdf, "/Width 24" ) && PdfHoldsText( output.Pdf, "/Height 40" );

    private static bool Unused( PrintOutput output ) => output.Layout.Findings.Any( finding => finding.Kind is PrintFindingKind.ReplacementCoverNotUsed or PrintFindingKind.ReplacementCoverNotReadable );

    private static string[] Messages( PrintOutput output, PrintFindingKind kind ) => [ .. output.Layout.Findings.Where( finding => finding.Kind == kind ).Select( finding => finding.Message ) ];

    private static string[] Items( XElement xmp, XName property ) => [ .. xmp.Descendants( property ).SelectMany( element => element.Descendants( PrintXmpRdf + "li" ) ).Select( item => item.Value ) ];

    private static string? Value( XElement xmp, XName property ) => xmp.Descendants( property ).SingleOrDefault()?.Value;
    /// <summary>The XMP packet of a PDF, which is written without a filter, parsed; null when the PDF has none.</summary>
    private static XElement? PrintXmp( ImmutableArray<byte> pdf )
    {
        const string start = "<x:xmpmeta", end = "</x:xmpmeta>";
        var text = Encoding.Latin1.GetString( [ .. pdf ] );
        var from = text.IndexOf( start, StringComparison.Ordinal );
        if ( from < 0 )
            return null;
        var to = text.IndexOf( end, from, StringComparison.Ordinal ) + end.Length;
        return XElement.Parse( Encoding.UTF8.GetString( Encoding.Latin1.GetBytes( text[ from .. to ] ) ) );
    }

    // #593, #689: the #457 book with its own cover page and the same book without one, created for each scenario.
    private static async Task<( Book WithCover, Book Coverless )> CoverBooksAsync() =>
        ( await PrintMatterBook( PrintCoverMetadata, PrintMatterCover, "<h1>Prva glava</h1><p>" + PrintLatinParagraph + "</p>" ),
            await PrintMatterBook( PrintCoverMetadata, "<h1>Uvod</h1><p>Tekst uvoda.</p>", "<h1>Prva glava</h1><p>" + PrintLatinParagraph + "</p>" ) );

    // #667. Create a fresh cover sample for each isolated print scenario.
    private static async Task<( string Image, string Text, string Missing )> CoverFilesAsync( string folder )
    {
        var unicodeFolder = Directory.CreateDirectory( Path.Combine( folder, "Корице ž" ) ).FullName;
        var image = Path.Combine( unicodeFolder, "нова корица.png" );
        await File.WriteAllBytesAsync( image, Convert.FromBase64String( PrintCoverPng ), cancellationToken: TestContext.Current.CancellationToken );
        var text = Path.Combine( folder, "korice.png" );
        await File.WriteAllTextAsync( text, "nije slika", cancellationToken: TestContext.Current.CancellationToken );
        var missing = Path.Combine( folder, "nema.png" );
        return ( image, text, missing );
    }
}
