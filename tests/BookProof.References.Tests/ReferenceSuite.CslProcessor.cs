using System.Globalization;
using System.Text.Json;
using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    private const string CslItemsFixture = """
        [
          {"id":"petrovic2020","type":"article-journal","title":"Čitanje knjiga u digitalnom dobu","container-title":"Zbornik Matice srpske",
           "volume":"12","issue":"3","page":"45-67","DOI":"10.1234/abc","language":"sr-Latn","issued":{"date-parts":[[2020,3,15]]},
           "author":[{"family":"Petrović","given":"Ana Marija"},{"family":"Žić","given":"Milan"}]},
          {"id":"nikolic2020a","type":"book","title":"Tipografija","edition":"2","publisher":"Clio","publisher-place":"Beograd",
           "issued":{"date-parts":[[2020]]},"author":[{"family":"Nikolić","given":"Nada"}]},
          {"id":"nikolic2020b","type":"book","title":"Prelom teksta","publisher":"Clio","publisher-place":"Beograd",
           "issued":{"date-parts":[[2020]]},"author":[{"family":"Nikolić","given":"Nada"}]},
          {"id":"jovanovic2021","type":"chapter","title":"Fusnote i napomene","container-title":"Priručnik za urednike","page":"101-9",
           "issued":{"date-parts":[[2021]]},"publisher":"Prosveta","publisher-place":"Novi Sad",
           "author":[{"family":"Jovanović","given":"Jelena"},{"family":"Ilić","given":"Ivan"},{"family":"Ђорђевић","given":"Ђорђе"}],
           "editor":[{"family":"Lukić","given":"Lazar"}]},
          {"id":"beethoven","type":"book","title":"Briefe","issued":{"date-parts":[[1810]]},"publisher":"Henle",
           "author":[{"family":"van Beethoven","given":"Ludwig"}]},
          {"id":"pravopis","type":"webpage","title":"Pravopis na mreži","URL":"https://example.org/pravopis?a=1&b=2"}
        ]
        """;
    /// <summary>Family names in both Serbian scripts, with the digraphs and diacritics that decide Serbian alphabetical order.</summary>
    private const string CslSerbianNamesFixture = """
        [
          {"id":"1","author":[{"family":"Šantić","given":"Aleksa"}]}, {"id":"2","author":[{"family":"Cvetković","given":"Ana"}]},
          {"id":"3","author":[{"family":"Njegoš","given":"Petar"}]}, {"id":"4","author":[{"family":"Džamić","given":"Dušan"}]},
          {"id":"5","author":[{"family":"Лукић","given":"Лука"}]}, {"id":"6","author":[{"family":"Ćosić","given":"Dobrica"}]},
          {"id":"7","author":[{"family":"Ljubić","given":"Lena"}]}, {"id":"8","author":[{"family":"Đorđević","given":"Đorđe"}]},
          {"id":"9","author":[{"family":"Zec","given":"Zoran"}]}, {"id":"10","author":[{"family":"Dimitrijević","given":"Dimitrije"}]},
          {"id":"11","author":[{"family":"C\u030colić","given":"Čedomir"}]}, {"id":"12","author":[{"family":"Žić","given":"Milan"}]},
          {"id":"13","author":[{"family":"Николић","given":"Нада"}]}
        ]
        """;
    private const string CslNoteStyleFixture = """
        <style xmlns="http://purl.org/net/xbiblio/csl" class="note" version="1.0">
          <info><title>Note fixture</title><id>urn:bookproof:test:note</id></info>
          <citation near-note-distance="2">
            <layout suffix="." delimiter="; ">
              <choose>
                <if position="ibid-with-locator">
                  <group delimiter=", "><text term="ibid" text-case="capitalize-first"/><text variable="locator"/></group>
                </if>
                <else-if position="ibid"><text term="ibid" text-case="capitalize-first"/></else-if>
                <else-if position="near-note">
                  <group delimiter=", "><names variable="author"><name form="short"/></names><text variable="locator"/></group>
                </else-if>
                <else-if position="subsequent">
                  <group delimiter=", ">
                    <names variable="author"><name form="short"/></names>
                    <text variable="locator"/>
                    <text variable="first-reference-note-number" prefix="see n. "/>
                  </group>
                </else-if>
                <else>
                  <group delimiter=", ">
                    <names variable="author"><name and="text"/></names>
                    <text variable="title" font-style="italic"/>
                    <date variable="issued"><date-part name="year"/></date>
                    <text variable="locator"/>
                  </group>
                </else>
              </choose>
            </layout>
          </citation>
        </style>
        """;

    private static CslStyle CslFixture( string name )
    {
        using var stream = typeof( ReferenceSuite ).Assembly.GetManifestResourceStream( "BookProof.Tests.Csl." + name ) ?? throw new InvalidOperationException( name );
        using var reader = new StreamReader( stream );
        return CslStyle.Parse( reader.ReadToEnd(), ct: TestContext.Current.CancellationToken );
    }

    /// <summary>A minimal independent style around the given citation layout, bibliography and macros.</summary>
    private static string CslStyleSource( string citationLayout, string bibliography = "", string macros = "", string citationAttributes = "" ) => $"""
        <style xmlns="http://purl.org/net/xbiblio/csl" version="1.0">
          <info><title>Fixture</title><id>urn:bookproof:test:fixture</id></info>
          {macros}
          <citation {citationAttributes}><layout>{citationLayout}</layout></citation>
          {bibliography}
        </style>
        """;

    private static ImmutableArray<CslItemData> CslItems( string json = CslItemsFixture ) => CslItemData.ParseJson( Encoding.UTF8.GetBytes( json ), ct: TestContext.Current.CancellationToken );

    private static CslCluster CslClusterOf( string id, params CslCite[] cites ) => new( id, [ .. cites ] );

    private static CslRendering RenderCsl( CslStyle style, IEnumerable<CslCluster> clusters, string? language = null, string json = CslItemsFixture ) => CslProcessor.Render( new( style, CslItems( json ), [ .. clusters ] )
    {
        Language = language
    }, ct: TestContext.Current.CancellationToken );
    /// <summary>Renders the bibliography of every item in the data, in the data's order as uncited items.</summary>
    private static CslRendering RenderCslBibliography( CslStyle style, string json, string? language = null )
    {
        var items = CslItems( json );
        return CslProcessor.Render( new( style, items, [] )
        {
            Language = language,
            UncitedItemIds = [ .. items.Select( item => item.Id ) ]
        }, ct: TestContext.Current.CancellationToken );
    }

    private static ImmutableArray<CslCluster> CslReadingOrder() => [ CslClusterOf( "c1", new CslCite( "petrovic2020" ) ),
        CslClusterOf( "c2", new CslCite( "nikolic2020b" ), new CslCite( "petrovic2020", "12-14" ) ),
        CslClusterOf( "c3", new CslCite( "nikolic2020a", "3", "chapter" ), new CslCite( "jovanovic2021" ) ),
        CslClusterOf( "c4", new CslCite( "beethoven", SuppressAuthor: true ), new CslCite( "pravopis" ) ) ];

    private static void SameText( string actual, string expected ) => Assert.True( actual == expected, $"Expected «{expected}» but rendered «{actual}»" );

    private static void SameTexts( IEnumerable<string> actual, params string[] expected ) => SameText( string.Join( " | ", actual ), string.Join( " | ", expected ) );

    [ Theory( DisplayName = "CSL name and locator labels share explicit plural overrides and retain their own contextual rules" ) ]
    [ InlineData( "always", "[editors] [pages]" ) ]
    [ InlineData( "never", "[editor] [page]" ) ]
    [ InlineData( "contextual", "[editors] [page]" ) ]
    public void PluralLabels( string plural, string ending )
    {
        const string items = """[{"id":"a","type":"book","editor":[{"family":"Alpha"},{"family":"Beta"}]}]""";
        var style = CslStyle.Parse( CslStyleSource( $"""
            <names variable="editor"><name form="short"/><label plural="{plural}" prefix=" [" suffix="]"/></names>
            <label variable="locator" plural="{plural}" prefix=" [" suffix="]"/>
            """ ), ct: TestContext.Current.CancellationToken );
        var cite = RenderCsl( style, [ CslClusterOf( "first", new CslCite( "a", "4" ) ) ], language: "en-US", json: items );
        Assert.EndsWith( ending, Assert.Single( cite.Citations ).Text, StringComparison.Ordinal );
    }

    private static void CslRefused( Action operation, string expectedMessage )
    {
        try
        {
            operation();
        }
        catch ( InvalidDataException error )
        {
            SameText( error.Message, expectedMessage );
            return;
        }

        Assert.Fail( "The CSL input should have been refused: " + expectedMessage );
    }

    // Issue #391 (render numeric styles from a compatible CSL processor; test official CSL styles): the unmodified IEEE style
    // from the CSL repository renders bracketed numbers in first-citation order, locators with their localized label, and
    // second-field-aligned entries, and it uses nothing the processor would have to report.
    [ Fact( DisplayName = "CSL renders the official IEEE style with numbered citations and bibliography entries" ) ]
    public void IeeeStyle()
    {
        var style = CslFixture( "ieee.csl" );
        var rendering = RenderCsl( style, CslReadingOrder() );
        Assert.True( style.Findings.IsEmpty && rendering.Findings.IsEmpty, string.Join( "; ", rendering.Findings.Select( finding => finding.Message ) ) );
        Assert.True( rendering.Language == "en-US" && rendering.BibliographyLayout == new CslBibliographyLayout( false, "flush", 1, 0 ) );
        SameTexts( rendering.Citations.Select( citation => citation.Text ), "[1]", "[1, pp. 12–14], [2]", "[3, Ch. 3], [4]", "[5], [6]" );
        SameTexts( rendering.Bibliography.Select( entry => entry.ItemId + "=" + entry.CitationNumber ), "petrovic2020=1", "nikolic2020b=2", "nikolic2020a=3", "jovanovic2021=4", "beethoven=5", "pravopis=6" );
        // Issue #393: a reader without CSL CSS still separates the number from the entry in XHTML.
        SameText( rendering.Bibliography[ 0 ].Xhtml, "<span class=\"csl-left-margin\">[1]</span> <span class=\"csl-right-inline\">A. M. Petrović and M. Žić, " + "“Čitanje knjiga u digitalnom dobu,” <i>Zbornik Matice srpske</i>, vol. 12, no. 3, pp. 45–67, Mar. 2020, doi: 10.1234/abc.</span>" );
        SameText( rendering.Bibliography[ 2 ].Text, "[3]N. Nikolić, Tipografija, 2nd ed. Beograd: Clio, 2020." );
        SameText( rendering.Bibliography[ 3 ].Text, "[4]J. Jovanović, I. Ilić, and Ђ. Ђорђевић, “Fusnote i napomene,” in Priručnik za urednike, L. Lukić, Ed., Novi Sad: Prosveta, 2021, pp. 101–9." );
        SameText( rendering.Bibliography[ 5 ].Text, "[6]“Pravopis na mreži.” [Online]. Available: https://example.org/pravopis?a=1&b=2" );
    }

    // Issue #391 (author-date styles, disambiguation, same author/year, locators, name particles, missing metadata; no
    // hardcoded APA imitation): an APA-like style written as CSL decides every detail of this output, including year suffixes
    // for one author's two works of 2020, et al. after the first of three authors, a suppressed author and a title standing
    // in for a missing author.
    [ Fact( DisplayName = "CSL renders an author-date style with year suffixes, et al., suppressed authors and substituted titles" ) ]
    public void AuthorDate()
    {
        var rendering = RenderCsl( CslFixture( "bookproof-author-date.csl" ), CslReadingOrder() );
        Assert.True( rendering.Findings.IsEmpty, string.Join( "; ", rendering.Findings.Select( finding => finding.Message ) ) );
        SameTexts( rendering.Citations.Select( citation => citation.Text ), "(Petrović & Žić, 2020)", "(Nikolić, 2020a; Petrović & Žić, 2020, pp. 12–14)", "(Jovanović et al., 2021; Nikolić, 2020b, chap. 3)", "(Pravopis na mreži, n.d.; 1810)" );
        SameTexts( rendering.Bibliography.Select( entry => entry.Text ), "Jovanović, J., Ilić, I., & Ђорђевић, Ђ. (2021). Fusnote i napomene. Priručnik za urednike, 101–109. Novi Sad: Prosveta.", "Nikolić, N. (2020a). Prelom teksta. Beograd: Clio.", "Nikolić, N. (2020b). Tipografija (2nd ed.). Beograd: Clio.", "Petrović, A. M., & Žić, M. (2020). Čitanje knjiga u digitalnom dobu. Zbornik Matice srpske, 12(3), 45–67. https://doi.org/10.1234/abc", "Pravopis na mreži (n.d.). https://example.org/pravopis?a=1&b=2", "van Beethoven, L. (1810). Briefe. Henle." );
        SameText( rendering.Bibliography[ 3 ].Xhtml, "Petrović, A. M., &amp; Žić, M. (2020). Čitanje knjiga u digitalnom dobu. <i>Zbornik Matice srpske</i>, " + "<i>12</i>(3), 45–67. https://doi.org/10.1234/abc" );
        Assert.True( rendering.BibliographyLayout is { HangingIndent: true } );
    }

    // Issue #391 (citation order changes, repeated references): numbers belong to the order of first citation, so moving a
    // citation earlier renumbers the bibliography, and a repeated reference keeps its number.
    [ Fact( DisplayName = "CSL renumbers numeric citations and the bibliography when the citation order changes" ) ]
    public void NumericRenumbering()
    {
        var style = CslFixture( "ieee.csl" );
        var reordered = RenderCsl( style, [ .. CslReadingOrder().Reverse() ] );
        SameTexts( reordered.Citations.Select( citation => citation.Text ), "[1], [2]", "[3, Ch. 3], [4]", "[5], [6, pp. 12–14]", "[6]" );
        SameTexts( reordered.Bibliography.Select( entry => entry.ItemId ), "beethoven", "pravopis", "nikolic2020a", "jovanovic2021", "nikolic2020b", "petrovic2020" );
        var collapsing = CslStyle.Parse( CslStyleSource( """<text variable="citation-number"/>""", citationAttributes: """collapse="citation-number" """ ).Replace( "<layout>", """<sort><key variable="citation-number"/></sort><layout prefix="[" suffix="]" delimiter=",">""", StringComparison.Ordinal ), ct: TestContext.Current.CancellationToken );
        var clusters = new[]
        {
            "petrovic2020",
            "nikolic2020a",
            "nikolic2020b",
            "jovanovic2021",
            "beethoven"
        }.Select( ( id, index ) => CslClusterOf( "n" + index, new CslCite( id ) ) ).Append( CslClusterOf( "all", new CslCite( "beethoven" ), new CslCite( "petrovic2020" ), new CslCite( "nikolic2020b" ), new CslCite( "nikolic2020a" ), new CslCite( "jovanovic2021", "7" ) ) );
        SameText( RenderCsl( collapsing, clusters ).Citations[ ^ 1 ].Text, "[1–3,4,5]" );
    }

    // Issue #391 (note styles, ibid/subsequent logic, locators): positions follow reading order across clusters: ibid repeats
    // the immediately preceding source (in the same cluster, or a previous cluster with that one cite), ibid with locator adds
    // or changes the locator, dropping the locator makes it subsequent, near-note falls within the style's note distance, and
    // a later subsequent citation names the note of the first reference.
    [ Fact( DisplayName = "CSL note style positions distinguish first, ibid, ibid with locator, near-note and subsequent citations" ) ]
    public void NotePositions()
    {
        // #675. Exercise the imported UTF-8 style through the same position checks as the text fixture.
        var style = CslStyle.Parse( System.Text.Encoding.UTF8.GetBytes( CslNoteStyleFixture ), ct: TestContext.Current.CancellationToken );
        Assert.Equal( "urn:bookproof:test:note", style.Id );
        var clusters = new CslCluster[]
        {
            new( "n1", [ new( "petrovic2020", "45" ) ], 1 ),
            new( "n2", [ new( "petrovic2020", "45" ) ], 2 ),
            new( "n3", [ new( "petrovic2020", "50" ) ], 3 ),
            new( "n4", [ new( "nikolic2020a" ) ], 4 ),
            new( "n5", [ new( "petrovic2020" ) ], 5 ),
            new( "n6", [ new( "nikolic2020a", "9" ) ], 6 ),
            new( "n9", [ new( "petrovic2020", "7" ) ], 9 ),
            new( "n10", [ new( "nikolic2020a" ), new( "nikolic2020a", "3" ) ], 10 ),
            new( "n11", [ new( "nikolic2020a", "3" ) ], 11 ),
            new( "n14", [ new( "nikolic2020a", "3" ) ], 14 ),
            new( "n20", [ new( "nikolic2020a" ) ], 20 )
        };
        Assert.True( style is { IsNoteStyle: true, HasBibliography: false } );
        SameTexts( RenderCsl( style, clusters ).Citations.Select( citation => citation.Text ), "Ana Marija Petrović and Milan Žić, Čitanje knjiga u digitalnom dobu, 2020, 45.", "Ibid.", "Ibid., 50.", "Nada Nikolić, Tipografija, 2020.", "Petrović, Žić.", "Nikolić, 9.", "Petrović, Žić, 7, see n. 1.", "Nikolić, see n. 4; Ibid., 3.", "Nikolić, 3.", "Ibid.", "Nikolić, see n. 4." );
    }

    // Issue #391 (Serbian styles and locales; Serbian names in both scripts; stated collation): a Serbian rendering takes the
    // bundled sr-Latn-RS or sr-Cyrl-RS terms and sorts by the Serbian alphabet of its script, treating dž, lj and nj as letters
    // and names in the other script as their transliteration; decomposed diacritics sort like composed ones.
    [ Fact( DisplayName = "CSL Serbian renderings use Serbian terms and sort names of both scripts by abeceda or azbuka" ) ]
    public void SerbianFormatting()
    {
        var byName = CslStyle.Parse( CslStyleSource( """<names variable="author"/>""", """
                    <bibliography><sort><key variable="author"/></sort>
                      <layout><names variable="author"><name form="short"/></names></layout></bibliography>
                    """ ), ct: TestContext.Current.CancellationToken );
        SameText( SortedNames( "sr-Latn-RS" ), "Cvetković C\u030colić Ćosić Dimitrijević Džamić Đorđević Лукић Ljubić Николић Njegoš Šantić Zec Žić" );
        SameText( SortedNames( "sr-Cyrl-RS" ), "Dimitrijević Đorđević Žić Zec Лукић Ljubić Николић Njegoš Ćosić Cvetković C\u030colić Džamić Šantić" );
        var authorDate = CslFixture( "bookproof-author-date.csl" );
        var latin = RenderCsl( authorDate, CslReadingOrder(), "sr-Latn-RS" );
        var cyrillic = RenderCsl( authorDate, CslReadingOrder(), "sr-Cyrl-RS" );
        Assert.True( latin.Findings.IsEmpty && cyrillic.Findings.IsEmpty && latin.Language == "sr-Latn-RS" && cyrillic.Language == "sr-Cyrl-RS" );
        SameText( latin.Citations[ 2 ].Text, "(Jovanović i dr., 2021; Nikolić, 2020b, pogl. 3)" );
        SameText( cyrillic.Citations[ 1 ].Text, "(Nikolić, 2020a; Petrović & Žić, 2020, стр. 12–14)" );
        SameText( latin.Bibliography[ 2 ].Text, "Nikolić, N. (2020b). Tipografija (2. izd.). Beograd: Clio." );
        SameText( RenderCsl( authorDate, [ CslClusterOf( "x", new CslCite( "pravopis" ) ) ], "sr-Cyrl-RS" ).Citations[ 0 ].Text, "(Pravopis na mreži, б. д.)" );
        var dates = CslStyle.Parse( CslStyleSource( """<date variable="issued" form="text"/>""" ), ct: TestContext.Current.CancellationToken );
        const string rangeItems = """
                                          [{"id":"days","issued":{"date-parts":[[2024,2,3],[2024,2,5]]}},{"id":"months","issued":{"date-parts":[[2024,2,3],[2024,3,5]]}},
                                           {"id":"years","issued":{"date-parts":[[2019],[2020]]}},{"id":"season","issued":{"date-parts":[[2021]],"season":3}}]
                                          """;
        var ranges = new[] { "days", "months", "years", "season" }.Select( id => CslClusterOf( id, new CslCite( id ) ) ).ToArray();
        SameTexts( RenderCsl( dates, ranges, "sr-Latn-RS", rangeItems ).Citations.Select( citation => citation.Text ), "3–5. februar 2024.", "3. februar–5. mart 2024.", "2019–2020.", "jesen 2021." );
        SameTexts( RenderCsl( dates, ranges, "en-US", rangeItems ).Citations.Select( citation => citation.Text ), "February 3–5, 2024", "February 3–March 5, 2024", "2019–2020", "Autumn 2021" );
        return;
        string SortedNames( string language ) => string.Join( " ", RenderCslBibliography( byName, CslSerbianNamesFixture, language ).Bibliography.Select( entry => entry.Text ) );
    }

    // Issue #391 (deterministic output; culture-invariant sorting with a stated collation): the result depends only on the
    // request, not on the current culture (Turkish dotted and dotless i, Serbian Cyrillic) or on the order of the items.
    [ Fact( DisplayName = "CSL output is identical under other cultures and for items supplied in another order" ) ]
    public void CultureIndependentRendering()
    {
        var styles = new[]
        {
            CslFixture( "ieee.csl" ),
            CslFixture( "bookproof-author-date.csl" ),
            CslStyle.Parse( CslStyleSource( """<text variable="title" text-case="uppercase"/>""" ),ct:TestContext.Current.CancellationToken )
        };
        var expected = Snapshot( CslItemsFixture );
        var reversed = "[" + string.Join( ",", JsonElement.Parse( CslItemsFixture ).EnumerateArray().Reverse().Select( item => item.GetRawText() ) ) + "]";
        var original = CultureInfo.CurrentCulture;
        try
        {
            foreach ( var culture in new[] { "tr-TR", "sr-Cyrl-RS", "ja-JP" }

            )
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo( culture );
                SameText( Snapshot( reversed ), expected );
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }

        Assert.True( expected.Contains( "FUSNOTE I NAPOMENE", StringComparison.Ordinal ) && !expected.Contains( 'İ' ) );
        return;
        string Snapshot( string json ) => string.Join( "\n",
            styles.SelectMany( style =>
        {
            var rendering = RenderCsl( style, CslReadingOrder(), json: json );
            return rendering.Citations.Select( citation => citation.Xhtml ).Concat( rendering.Bibliography.Select( entry => entry.Xhtml ) );
        } ) );
    }

    // Issue #391 (malformed CSL; safe processing without network): a style or locale is read without a DTD, entities or a
    // resolver and within named limits, so entity expansion, external entities, oversized or deeply nested input, invalid
    // encoding, recursive macros and exponential macro fan-out are refused with localized errors instead of hanging or
    // reaching the network.
    [ Fact( DisplayName = "CSL refuses hostile, oversized, recursive and malformed styles and locales" ) ]
    public void UnsafeStyles()
    {
        const string laughs = """
                                      <?xml version="1.0"?><!DOCTYPE style [<!ENTITY a "aaaaaaaaaa"><!ENTITY b "&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;">]>
                                      <style xmlns="http://purl.org/net/xbiblio/csl" version="1.0"><citation><layout><text value="&b;"/></layout></citation></style>
                                      """;
        const string external = """
                                        <?xml version="1.0"?><!DOCTYPE style [<!ENTITY secret SYSTEM "file:///etc/passwd">]>
                                        <style xmlns="http://purl.org/net/xbiblio/csl" version="1.0"><citation><layout><text value="&secret;"/></layout></citation></style>
                                        """;
        CslRefused( () => CslStyle.Parse( laughs, ct: TestContext.Current.CancellationToken ), ReferenceUiText.CslStyleMalformed );
        CslRefused( () => CslStyle.Parse( external, ct: TestContext.Current.CancellationToken ), ReferenceUiText.CslStyleMalformed );
        CslRefused( () => CslStyle.Parse( "<style", ct: TestContext.Current.CancellationToken ), ReferenceUiText.CslStyleMalformed );
        CslRefused( () => CslStyle.Parse( "<style version='1.0'><citation><layout/></citation></style>", ct: TestContext.Current.CancellationToken ), ReferenceUiText.CslStyleMalformed );
        CslRefused( () => CslStyle.Parse( new byte[] { 0x3c, 0xff, 0x3e }, ct: TestContext.Current.CancellationToken ), ReferenceUiText.CslStyleMalformed );
        CslRefused( () => CslStyle.Parse( CslStyleSource( "" ).Replace( "version=\"1.0\"", "version=\"2.0\"", StringComparison.Ordinal ), ct: TestContext.Current.CancellationToken ),
            ErrorText.Format( ReferenceUiText.CslStyleVersion, "2.0" ) );
        CslRefused( () => CslStyle.Parse( CslStyleSource( "" ) + new string( ' ', CslLimits.MaximumStyleCharacters ), ct: TestContext.Current.CancellationToken ),
            ErrorText.Format( ReferenceUiText.CslStyleTooLarge, CslLimits.MaximumStyleCharacters ) );
        const int depth = CslLimits.MaximumElementDepth;
        CslRefused( () => CslStyle.Parse( CslStyleSource( string.Concat( Enumerable.Repeat( "<group>", depth ) ) + string.Concat( Enumerable.Repeat( "</group>", depth ) ) ), ct: TestContext.Current.CancellationToken ),
            ErrorText.Format( ReferenceUiText.CslDocumentTooComplex, CslLimits.MaximumElements, CslLimits.MaximumElementDepth ) );
        CslRefused( () => CslStyle.Parse( """
                                                  <style xmlns="http://purl.org/net/xbiblio/csl" version="1.0"><info><title>Child</title>
                                                  <link href="http://www.zotero.org/styles/apa" rel="independent-parent"/></info></style>
                                                  """, ct: TestContext.Current.CancellationToken ), ErrorText.Format( ReferenceUiText.CslStyleDependent, "http://www.zotero.org/styles/apa" ) );
        CslRefused( () => CslStyle.Parse( CslStyleSource( """<text macro="missing"/>""" ), ct: TestContext.Current.CancellationToken ), ErrorText.Format( ReferenceUiText.CslStyleUnknownMacro, "missing" ) );
        var recursion = ErrorText.Format( ReferenceUiText.CslStyleMacroDepth, CslLimits.MaximumMacroDepth );
        CslRefused( () => CslStyle.Parse( CslStyleSource( """<text macro="a"/>""", macros: """<macro name="a"><text macro="b"/></macro><macro name="b"><group><text macro="a"/></group></macro>""" ), ct: TestContext.Current.CancellationToken ), recursion );
        var chain = string.Concat( Enumerable.Range( 0, CslLimits.MaximumMacroDepth + 1 ).Select( index => $"""<macro name="m{index}"><text macro="m{index + 1}"/></macro>""" ) );
        CslRefused( () => CslStyle.Parse( CslStyleSource( """<text macro="m0"/>""", macros: chain + $"""<macro name="m{CslLimits.MaximumMacroDepth + 1}"><text value="x"/></macro>""" ), ct: TestContext.Current.CancellationToken ), recursion );
        const int fanOutLevels = 20;
        var fanOut = string.Concat( Enumerable.Range( 0, fanOutLevels ).Select( index => $"""<macro name="f{index}"><text macro="f{index + 1}"/><text macro="f{index + 1}"/></macro>""" ) );
        var explosive = CslStyle.Parse( CslStyleSource( """<text macro="f0"/>""", macros: fanOut + $"""<macro name="f{fanOutLevels}"><text value="x"/></macro>""" ), ct: TestContext.Current.CancellationToken );
        CslRefused( () => RenderCsl( explosive, [ CslClusterOf( "c", new CslCite( "petrovic2020" ) ) ] ), ErrorText.Format( ReferenceUiText.CslRenderBudgetExceeded, CslLimits.MaximumRenderSteps ) );
        CslRefused( () => CslLocale.Parse( external.Replace( "style", "locale", StringComparison.Ordinal ), ct: TestContext.Current.CancellationToken ), ReferenceUiText.CslLocaleMalformed );
        CslRefused( () => CslLocale.Parse( """<locale xmlns="http://purl.org/net/xbiblio/csl" version="1.0"/>""", ct: TestContext.Current.CancellationToken ), ReferenceUiText.CslLocaleMalformed );
        CslRefused( () => CslLocale.Parse( new string( ' ', CslLimits.MaximumLocaleCharacters + 1 ), ct: TestContext.Current.CancellationToken ), ErrorText.Format( ReferenceUiText.CslLocaleTooLarge, CslLimits.MaximumLocaleCharacters ) );
    }

    // Issue #391 (report unsupported CSL instead of dropping output silently; document processor limitations): each element,
    // attribute and value outside the supported vocabulary is a finding with its style line, while the supported parts of the
    // same layout still render. Given-name disambiguation, year collapsing and the Chicago page ranges are supported now, so
    // the style asked for year-suffix-ranged collapsing. Issue #687 (transferred #391 open point) made year-suffix-ranged
    // collapsing and subsequent-author-substitute supported, so the citation and the bibliography now state values CSL does
    // not define (collapse="year-ranged", an unknown substitute rule), which are reported on the same lines instead;
    // et-al-subsequent-min stays unsupported on cs:name, where CSL does not allow it.
    [ Fact( DisplayName = "CSL reports unsupported style elements, attributes and values with their lines and renders the rest" ) ]
    public void UnsupportedFeatures()
    {
        var style = CslStyle.Parse( """
                                            <style xmlns="http://purl.org/net/xbiblio/csl" version="1.0" page-range-format="chicago">
                                              <info><title>Unsupported</title></info>
                                              <citation disambiguate-add-givenname="true" collapse="year-ranged">
                                                <layout delimiter="; ">
                                                  <text variable="title" vertical-align="sup" text-case="reverse"/>
                                                  <intext/>
                                                  <names variable="author"><name et-al-subsequent-min="2"/></names>
                                                </layout>
                                              </citation>
                                              <bibliography subsequent-author-substitute="———" subsequent-author-substitute-rule="partial-all"><layout><text variable="title"/></layout></bibliography>
                                            </style>
                                            """, ct: TestContext.Current.CancellationToken );
        SameTexts( style.Findings.Select( finding => $"{finding.Kind} {finding.Subject} {finding.Line}" ), "UnsupportedValue citation/@collapse=year-ranged 3", "UnsupportedValue text/@text-case=reverse 5", "UnsupportedElement intext 6", "UnsupportedAttribute name/@et-al-subsequent-min 7", "UnsupportedValue bibliography/@subsequent-author-substitute-rule=partial-all 10" );
        SameText( style.Findings[ 2 ].Message, ErrorText.Format( ReferenceUiText.CslFindingUnsupportedElement, "intext", 6 ) );
        var rendering = RenderCsl( style, [ CslClusterOf( "c", new CslCite( "nikolic2020a" ) ) ] );
        Assert.True( rendering.Findings.Take( style.Findings.Length ).SequenceEqual( style.Findings ) );
        SameText( rendering.Citations[ 0 ].Xhtml, "<sup>Tipografija</sup>Nada Nikolić" );
    }

    // Issue #391 (unknown locale; missing metadata; locale and style resources with license verification): a language without
    // a bundled locale falls back to en-US with a finding, a supplied locale file replaces the bundled one, and data the style
    // cannot render (an unknown cited item, an empty entry, an undefined term) is reported.
    [ Fact( DisplayName = "CSL reports locale fallback, unresolved items, empty output and undefined terms" ) ]
    public void LocaleFallback()
    {
        var style = CslStyle.Parse( CslStyleSource( """<group delimiter=" "><text term="and"/><text term="no-such-term"/><text variable="title"/></group>""", """<bibliography><layout><text variable="publisher"/></layout></bibliography>""" ), ct: TestContext.Current.CancellationToken );
        var german = RenderCsl( style, [ CslClusterOf( "c", new CslCite( "nikolic2020a" ), new CslCite( "unknown" ) ), CslClusterOf( "e", new CslCite( "pravopis" ) ) ], "de-DE" );
        SameText( german.Language, "en-US" );
        SameTexts( german.Citations.Select( citation => citation.Text ), "and Tipografija", "and Pravopis na mreži" );
        SameTexts( german.Findings.Select( finding => $"{finding.Kind} {finding.Subject}" ), "LocaleFallback de-DE → en-US", "UnresolvedItem unknown", "MissingTerm no-such-term (long)", "EmptyOutput pravopis" );
        SameText( german.Findings[ 1 ].Message, ErrorText.Format( ReferenceUiText.CslFindingUnresolvedItem, "unknown" ) );
        Assert.True( RenderCsl( style, [], "en-GB" ).Findings.Any( finding => finding is { Kind: CslFindingKind.LocaleFallback, Subject: "en-GB → en-US" } ) );
        Assert.False( RenderCsl( style, [], "sr" ).Findings.Any( finding => finding.Kind == CslFindingKind.LocaleFallback ) );
        Assert.True( CslLocale.BundledLanguages.SequenceEqual( [ "en-US", "sr-Cyrl-RS", "sr-Latn-RS" ] ) );
        var supplied = CslLocale.Parse( """
                                                <locale xmlns="http://purl.org/net/xbiblio/csl" version="1.0" xml:lang="de-DE"><terms><term name="and">und</term></terms></locale>
                                                """, ct: TestContext.Current.CancellationToken );
        var withLocale = CslProcessor.Render( new( style, CslItems(), [ CslClusterOf( "c", new CslCite( "nikolic2020a" ) ) ] )
        {
            Language = "de-DE",
            Locale = supplied
        }, ct: TestContext.Current.CancellationToken );
        SameText( withLocale.Citations[ 0 ].Text, "und Tipografija" );
        Assert.True( withLocale.Language == "de-DE" && !withLocale.Findings.Any( finding => finding.Kind == CslFindingKind.LocaleFallback ) );
    }

    // Issue #391 (return safe semantic XHTML fragments, never raw untrusted markup): data cannot add elements or attributes;
    // only the CSL JSON formatting tags become formatting, nocase text keeps its case, and characters XML cannot hold are
    // removed, so every fragment parses as XHTML phrasing content.
    [ Fact( DisplayName = "CSL output escapes markup from data and keeps only CSL rich-text formatting" ) ]
    public void EscapeMarkup()
    {
        const string hostile = """
                                       [{"id":"x","title":"<script>alert(1)</script> <i>Kurziv</i> & <span class=\"nocase\">iPhone</span> <b onclick=\"x\">b</b>\u0001 📖",
                                         "author":[{"literal":"Institut \"<img src=x>\""}]}]
                                       """;
        var style = CslStyle.Parse( CslStyleSource( """<text variable="title" text-case="uppercase"/><names variable="author" prefix=" — "/>""" ), ct: TestContext.Current.CancellationToken );
        var citation = RenderCsl( style, [ CslClusterOf( "c", new CslCite( "x", Prefix: "<em>see</em> " ) ) ], json: hostile ).Citations[ 0 ];
        SameText( citation.Xhtml, "&lt;em&gt;see&lt;/em&gt; &lt;SCRIPT&gt;ALERT(1)&lt;/SCRIPT&gt; <i>KURZIV</i> &amp; iPhone " + "&lt;B ONCLICK=&quot;X&quot;&gt;B&lt;/B&gt; 📖 — Institut &quot;&lt;img src=x&gt;&quot;" );
        var fragment = XElement.Parse( "<p xmlns='http://www.w3.org/1999/xhtml'>" + citation.Xhtml + "</p>" );
        Assert.True( fragment.Descendants().All( element => element.Name.LocalName == "i" )
            && !fragment.Descendants().Any( element => element.HasAttributes ) );
        Assert.True( !citation.Text.Contains( '\u0001' ) && citation.Text.Contains( "📖", StringComparison.Ordinal ) );
    }

    // Issue #393: links from a bibliography's explicit URL field survive XHTML output without absorbing the style's
    // affixes or turning other URI schemes into links.
    [ Fact( DisplayName = "CSL links explicit bibliography web URLs and leaves citation text unchanged" ) ]
    public void ExplicitLinks()
    {
        const string json = """
                    [{"id":"site","URL":"https://example.org/?a=1&b=2"},{"id":"other","URL":"javascript:alert(1)"}]
                    """;
        const string layout = """<text variable="URL" prefix="Available: " suffix="."/>""";
        var style = CslStyle.Parse( CslStyleSource( layout, $"<bibliography><layout>{layout}</layout></bibliography>" ), ct: TestContext.Current.CancellationToken );
        var rendering = RenderCsl( style, [ CslClusterOf( "one", new CslCite( "site" ) ), CslClusterOf( "two", new CslCite( "other" ) ) ], json: json );
        var entry = rendering.Bibliography.Single( item => item.ItemId == "site" );
        SameText( entry.Xhtml, "Available: <a href=\"https://example.org/?a=1&amp;b=2\">https://example.org/?a=1&amp;b=2</a>." );
        SameText( entry.Text, "Available: https://example.org/?a=1&b=2." );
        SameText( rendering.Bibliography.Single( item => item.ItemId == "other" ).Xhtml, "Available: javascript:alert(1)." );
        Assert.True( rendering.Citations.All( item => !item.Xhtml.Contains( "<a ", StringComparison.Ordinal ) ), "A bibliography link was added to citation text" );
    }

    // Issue #391 (process the canonical semantic citation model; separate pure rendering from persistence): the project's
    // offline record snapshots and citation clusters render through the same processor without changing the library.
    [ Fact( DisplayName = "CSL renders project citation records and clusters from their offline snapshots" ) ]
    public void ProjectCitations()
    {
        var key = new BibliographicKey( "zotero", "user:7", "AB/12" );
        var record = new BibliographicItem( key,
            new()
            {
                Type = "JOUR",
                Title = "Читање",
                Container = "Зборник",
                Date = "2024/02/03",
                Creators = [ new( "author", "Жић", "Ана" ), new( "author", Literal: "Институт за српски језик" ) ]
            } );
        var occurrence = new CitationOccurrence( Guid.Parse( "6d8f7c2a-0000-4000-8000-000000000001" ), CitationOwnership.LinkedExisting, new( "book.xhtml", "p1", "[1]" ), [ new( key, "page", "12" ) ] );
        var library = new CitationLibrary
        {
            Items = [ record ],
            Occurrences = [ occurrence ]
        };
        var rendering = CslProcessor.Render( new( CslFixture( "ieee.csl" ), [ .. library.Items.Select( CslItemData.FromBibliographic ) ], [ .. library.Occurrences.Select( item => CslCluster.FromOccurrence( item ) ) ] )
        {
            Language = "sr-Cyrl-RS"
        },
            ct: TestContext.Current.CancellationToken );
        SameText( CslItemData.IdOf( key ), "zotero/user:7/AB%2F12" );
        SameText( rendering.Citations.Single().ClusterId, "6d8f7c2a-0000-4000-8000-000000000001" );
        SameText( rendering.Citations.Single().Text, "[1, стр. 12]" );
        SameText( rendering.Bibliography.Single().Text, "[1]А. Жић и Институт за српски језик, „Читање“, Зборник, феб. 2024." );
        Assert.True( library == new CitationLibrary
        {
            Items = [ record ],
            Occurrences = [ occurrence ]
        } );
    }

    // Issue #391 (named limits; cancellation; malformed metadata): item data and requests beyond the named limits, malformed
    // CSL JSON and repeated item IDs are refused, and a canceled token stops parsing and rendering.
    [ Fact( DisplayName = "CSL enforces item limits, refuses malformed item data and stops for a canceled token" ) ]
    public void ItemLimits()
    {
        CslRefused( () => CslItems( "{}" ), ReferenceUiText.CslItemsMalformed );
        CslRefused( () => CslItems( """[{"title":"No ID"}]""" ), ReferenceUiText.CslItemsMalformed );
        CslRefused( () => CslItems( """[{"id":"a"},{"id":"a"}]""" ), ErrorText.Format( ReferenceUiText.CslDuplicateItem, "a" ) );
        CslRefused( () => CslItems( string.Concat( Enumerable.Repeat( "[", CslLimits.MaximumItemDataDepth + 1 ) ) ), ReferenceUiText.CslItemsMalformed );
        var style = CslFixture( "ieee.csl" );
        var many = Enumerable.Range( 0, CslLimits.MaximumItems + 1 ).Select( index => new CslItemData( index.ToString( CultureInfo.InvariantCulture ), "book", ImmutableDictionary<string, string>.Empty, ImmutableDictionary<string, ImmutableArray<CslName>>.Empty, ImmutableDictionary<string, CslDate>.Empty ) ).ToImmutableArray();
        CslRefused( () => CslProcessor.Render( new( style, many, [] ), ct: TestContext.Current.CancellationToken ), ErrorText.Format( ReferenceUiText.CslTooManyItems, CslLimits.MaximumItems ) );
        var cites = new CslCluster( "all", [ .. Enumerable.Repeat( new CslCite( "petrovic2020" ), CslLimits.MaximumCites + 1 ) ] );
        CslRefused( () => CslProcessor.Render( new( style, CslItems(), [ cites ] ), ct: TestContext.Current.CancellationToken ),
            ErrorText.Format( ReferenceUiText.CslTooManyCites, CslLimits.MaximumCites ) );
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Canceled( () => CslStyle.Parse( CslStyleSource( "" ), canceled.Token ) );
        Canceled( () => CslItemData.ParseJson( Encoding.UTF8.GetBytes( CslItemsFixture ), canceled.Token ) );
        Canceled( () => CslProcessor.Render( new( style, CslItems(), CslReadingOrder() ), canceled.Token ) );
    }
}
