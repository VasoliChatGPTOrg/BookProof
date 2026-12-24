using Xunit;

namespace Vipl.BookProof.PrintModel.Tests;

public sealed partial class PrintModelSuite
{
    /// <summary>The metadata.opf Calibre 9.19 writes beside a book (<c>metadata_to_opf</c>): the sort names of all authors on each, and a date it does not know.</summary>
    private const string CalibreOpf = """
        <?xml version='1.0' encoding='utf-8'?>
        <package xmlns="http://www.idpf.org/2007/opf" unique-identifier="uuid_id" version="2.0">
          <metadata xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:opf="http://www.idpf.org/2007/opf">
            <dc:identifier opf:scheme="calibre" id="calibre_id">17</dc:identifier>
            <dc:title>Штампа и „корице“</dc:title>
            <dc:creator opf:file-as="Петровић, Петар &amp; Anić, Ana" opf:role="aut">Петар Петровић</dc:creator>
            <dc:creator opf:file-as="Петровић, Петар &amp; Anić, Ana" opf:role="aut">Ana Anić</dc:creator>
            <dc:contributor opf:file-as="calibre" opf:role="bkp">calibre (9.19.0) [https://calibre-ebook.com]</dc:contributor>
            <dc:date>0101-01-01T00:00:00+00:00</dc:date>
            <dc:description>&lt;div&gt;&lt;p&gt;Prvi &lt;em&gt;pasus&lt;/em&gt;,
              u dva reda.&lt;/p&gt;&lt;p&gt;Drugi &amp;amp; treći.&lt;br&gt;Kraj.&lt;/p&gt;&lt;/div&gt;</dc:description>
            <dc:publisher>Издавач д.о.о.</dc:publisher>
            <dc:identifier opf:scheme="ISBN">9788652100001</dc:identifier>
            <dc:rights>CC BY 4.0</dc:rights>
            <dc:language>srp</dc:language>
            <dc:subject>proza</dc:subject>
            <dc:subject>ogled</dc:subject>
            <meta name="calibre:series" content="Edicija; druga"/>
            <meta name="calibre:series_index" content="2.50"/>
            <meta name="calibre:rating" content="9"/>
            <meta name="calibre:timestamp" content="2026-05-01T10:00:00+00:00"/>
            <meta name="calibre:title_sort" content="Штампа; корице"/>
          </metadata>
          <guide/>
        </package>
        """;

    // Issue #701 ("Import supported OPF fields into the output-only print metadata overrides. Document field mappings, missing values and
    // precedence against existing overrides and book metadata"; the parity gap --read-metadata-from-opf of #427): a field the file states
    // replaces the override of that field, one it does not state leaves it, and what neither states still comes from the book.
    [ Fact( DisplayName = "The metadata of an OPF file replaces the overrides of the fields it states, leaves the others, and the book fills what neither states" ) ]
    public void ImportsOpfMetadata()
    {
        var profile = PrintProfileStating( ( "metaTitle", "Stari naslov" ), ( "metaProducer", "Štamparija" ), ( "metaPublicationDate", "2020" ), ( "gutter", 9 ) );
        var imported = PrintMetadataImport.Read( profile, Opf( CalibreOpf ) );
        var expected = PrintProfileStating( ( "metaProducer", "Štamparija" ),
            ( "metaPublicationDate", "2020" ),
            ( "gutter", 9 ),
            ( "metaTitle", "Штампа и „корице“" ),
            ( "metaAuthor", "Петар Петровић, Ana Anić" ),
            ( "metaAuthorSort", "Петровић, Петар & Anić, Ana" ),
            ( "metaTitleSort", "Штампа; корице" ),
            ( "metaPublisher", "Издавач д.о.о." ),
            ( "metaLanguage", "sr" ),
            ( "metaISBN", "9788652100001" ),
            ( "metaSeries", "Edicija; druga" ),
            ( "metaSeriesIndex", "2.5" ),
            ( "metaTags", "proza, ogled" ),
            ( "metaDescription", "Prvi pasus, u dva reda.\nDrugi & treći.\nKraj." ),
            ( "metaRating", "4.5" ) );
        Assert.Equal( expected, imported.Profile );
        Assert.Equal( [ "metaTitle", "metaAuthor", "metaAuthorSort", "metaTitleSort", "metaPublisher", "metaLanguage", "metaISBN", "metaSeries", "metaSeriesIndex", "metaTags", "metaDescription", "metaRating" ], imported.Stated );
        Assert.Empty( imported.Refused );

        ImmutableArray<MetadataItem> book = [ new( "title", "Naslov knjige", "" ), new( "date", "2026-05-01", "" ), new( "rights", "Sva prava zadržana", "" ) ];
        var output = PrintOutputMetadata.Read( PrintMetadataImport.Read( PrintProfileStating(), Opf( CalibreOpf ) ).Profile, book, "knjiga.epub" );
        Assert.True( output is { Title: "Штампа и „корице“", PublicationDate: "2026-05-01", Rights: "Sva prava zadržana", Producer: "" }, "The book did not fill what the file does not state: " + output );
    }

    // #675, #457. Reading the same print profile twice creates independent lists of overridden fields.
    [ Fact ]
    public void OutputMetadataComparesOverridesInOrder()
    {
        var profile = PrintProfileStating( ( "metaTitle", "Naslov" ), ( "metaAuthor", "Ana" ) );
        var first = PrintOutputMetadata.Read( profile, [], "" );
        var second = PrintOutputMetadata.Read( profile, [], "" );
        Assert.Equal( first, second );
        Assert.Equal( first.GetHashCode(), second.GetHashCode() );
        Assert.NotEqual( first, second with
        {
            Overridden = [ "metaAuthor", "metaTitle" ]
        } );
        Assert.NotEqual( first, second with
        {
            Rights = "CC BY"
        } );
    }

    // Issue #701 (the decision recorded there: "an OPF and a book with the same metadata print alike"): the file is read by the rules of
    // #457 and #593 for a book's own package, in the EPUB 3 form as well.
    [ Fact( DisplayName = "An OPF file prints the same metadata as a book whose package document states it" ) ]
    public void OpfPrintsLikeItsBook()
    {
        const string epub3 = """
            <package xmlns="http://www.idpf.org/2007/opf" version="3.0"><metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
              <dc:identifier>urn:isbn:9788652100001</dc:identifier><dc:title id="t">Štampa</dc:title><meta refines="#t" property="file-as">Štampa, prva</meta>
              <dc:creator id="a">Ana Anić</dc:creator><meta refines="#a" property="file-as">Anić, Ana</meta><dc:language>sr-Latn</dc:language><dc:date>2026-05-01</dc:date>
              <meta property="belongs-to-collection" id="c">Edicija</meta><meta refines="#c" property="group-position">3</meta><meta name="calibre:series" content="Druga"/>
            </metadata></package>
            """;
        foreach ( var opf in new[] { CalibreOpf, epub3 } )
        {
            var book = PrintOutputMetadata.Read( PrintProfileStating(), Metadata( opf ), "" );
            var imported = PrintOutputMetadata.Read( PrintMetadataImport.Read( PrintProfileStating(), Opf( opf ) ).Profile, [], "" );
            Assert.Equal( book, imported with
            {
                Overridden = book.Overridden,
                Rights = book.Rights
            } );
        }

        Assert.True( PrintOutputMetadata.Read( PrintProfileStating(), Metadata( epub3 ), "" ) is { Series: "Edicija", SeriesIndex: "3", TitleSort: "Štampa, prva", AuthorSort: "Anić, Ana" }, "The EPUB 3 collection did not come before Calibre's series" );
    }

    // Issue #701 ("supported OPF fields"; the forms Calibre 9.19 writes, opf2.py and opf3.py): the language by its two-letter code
    // (BCP 47), a series index only with its series and in its shortest form, a rating of none as no rating, as Calibre itself reads it,
    // and a description written as HTML as its text. A date is that of the publication (OPF 2.0.1, 2.2.7), never of another event.
    [ Theory( DisplayName = "The forms in which OPF files state a language, a series index, a rating, a date and a description are read as what they mean" ) ]
    [ InlineData( "<dc:language>srp</dc:language>", "metaLanguage", "sr" ) ]
    [ InlineData( "<dc:language>srp-Latn</dc:language>", "metaLanguage", "sr-Latn" ) ]
    [ InlineData( "<dc:language>cnr</dc:language>", "metaLanguage", "cnr" ) ]
    [ InlineData( "<dc:language>und</dc:language>", "metaLanguage", null ) ]
    [ InlineData( "<meta name='calibre:series_index' content='1.0'/>", "metaSeriesIndex", null ) ]
    [ InlineData( "<meta name='calibre:series' content='Edicija'/><meta name='calibre:series_index' content='1.0'/>", "metaSeriesIndex", "1" ) ]
    [ InlineData( "<meta name='calibre:rating' content='7.0'/>", "metaRating", "3.5" ) ]
    [ InlineData( "<meta name='calibre:rating' content='0.0'/>", "metaRating", null ) ]
    [ InlineData( "<meta property='calibre:rating'>8</meta>", "metaRating", "4" ) ]
    [ InlineData( "<dc:date opf:event='modification'>2024-02-03</dc:date><dc:date>2001</dc:date><dc:date opf:event='publication'>1999</dc:date>", "metaPublicationDate", "1999" ) ]
    [ InlineData( "<dc:date opf:event='creation'>2024-02-03</dc:date><dc:date opf:event='original-publication'>1813</dc:date>", "metaPublicationDate", "1813" ) ]
    [ InlineData( "<dc:date opf:event='modification'>2024-02-03</dc:date>", "metaPublicationDate", null ) ]
    [ InlineData( "<dc:description>Ako je a &lt; b i c > d, onda</dc:description>", "metaDescription", "Ako je a < b i c > d, onda" ) ]
    [ InlineData( "<dc:description>Petar &amp;amp; Ana</dc:description>", "metaDescription", "Petar & Ana" ) ]
    [ InlineData( "<dc:description>Uvod&lt;ul&gt;&lt;li&gt;prvo&lt;/li&gt;&lt;li&gt;drugo&lt;/li&gt;&lt;/ul&gt;kraj</dc:description>", "metaDescription", "Uvod\nprvo\ndrugo\nkraj" ) ]
    public void ReadsOpfForms( string metadata, string key, string? value ) =>
        Assert.Equal( value, PrintPackageMetadata.Read( Metadata( Package( metadata ) ) ).GetValueOrDefault( key ) );

    // Issue #701 ("reject unreadable and malformed inputs without partial changes. Keep errors localized"): a value the print cannot use is
    // named and its override stays; a file that is no package document, or states nothing a print uses, is refused as a whole.
    [ Fact( DisplayName = "A value the print cannot use is left out and named, and a file that is no package document or states nothing is refused" ) ]
    public void RefusesUnusableOpf()
    {
        var profile = PrintProfileStating( ( "metaLanguage", "sr-Cyrl" ), ( "metaDescription", "Opis" ) );
        var partial = PrintMetadataImport.Read( profile, Opf( Package( $"<dc:title>Naslov</dc:title><dc:language>srpski jezik</dc:language><dc:description>{new string( 'a', PrintSettingDefinition.MaximumTextLength + 1 )}</dc:description>" ) ) );
        Assert.Equal( PrintProfiles.Set( profile, "metaTitle", PrintSettingValue.Of( "Naslov" ) ), partial.Profile );
        Assert.Equal( [ "metaTitle" ], partial.Stated );
        Assert.Equal( [ "metaLanguage", "metaDescription" ], partial.Refused );

        ( string Name, string File, string Message )[] refused =
        [
            ( "no XML", "Naslov: Štampa", PrintModelText.PrintMetadataFileNotPackage ),
            ( "an empty file", "", PrintModelText.PrintMetadataFileNotPackage ),
            ( "a file cut short", CalibreOpf[ .. 900 ], PrintModelText.PrintMetadataFileNotPackage ),
            ( "another XML document", "<html><head><title>Štampa</title></head></html>", PrintModelText.PrintMetadataFileNotPackage ),
            ( "a document type with entities", "<!DOCTYPE package [<!ENTITY t 'Štampa'>]>" + Package( "<dc:title>&t;</dc:title>" ), PrintModelText.PrintMetadataFileNotPackage ),
            ( "no metadata", "<package xmlns='http://www.idpf.org/2007/opf'/>", PrintModelText.PrintMetadataFileStatesNothing ),
            ( "only a field no setting overrides", Package( "<dc:title> </dc:title><dc:rights>CC BY 4.0</dc:rights>" ), PrintModelText.PrintMetadataFileStatesNothing ),
            ( "only a value the print cannot use", Package( "<dc:language>srpski jezik</dc:language>" ), PrintModelText.PrintMetadataFileStatesNothing )
        ];
        foreach ( var ( name, file, message ) in refused )
        {
            var exception = Assert.Throws<InvalidDataException>( () => PrintMetadataImport.Read( profile, Opf( file ) ) );
            Assert.True( exception.Message == message, name + ": " + exception.Message );
        }
    }

    private static string Package( string metadata ) => $"<package xmlns='http://www.idpf.org/2007/opf'><metadata xmlns:dc='http://purl.org/dc/elements/1.1/' xmlns:opf='http://www.idpf.org/2007/opf'>{metadata}</metadata></package>";

    private static ImmutableArray<byte> Opf( string text ) => [ .. Encoding.UTF8.GetBytes( text ) ];

    private static ImmutableArray<MetadataItem> Metadata( string opf ) => [ .. PackageDocument.Metadata( XDocument.Parse( opf ) ) ];
}
