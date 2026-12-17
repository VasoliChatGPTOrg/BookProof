using Xunit;

namespace Vipl.BookProof.Typography.Tests;

// #650 and #667. Preserve the original CoreSuite.TypographyEditing cases and assertions with their owner.
public sealed partial class TypographySuite
{
    [ Fact( DisplayName = "Typography quote previews follow explicit language and convention without changing other languages or attributes" ) ]
    public void AppliesQuoteLanguage()
    {
        var source = XhtmlSource( "<p lang='en-US' title='&quot;attribute&quot;'>&quot;Don&apos;t <em id='em'>stop</em>&quot; in &apos;99.</p>" + "<p lang='sr-Latn'>&quot;Reč&quot; O&apos;Nil</p><p lang='fr'>&quot;Mot&quot;</p><p lang=''>\"Unknown\"</p>" );
        foreach ( var ( language, expected ) in new[]
        {
            ( "en", "“Don’t stop” in ’99." ),
            ( "sr-Latn", "„Reč“ O’Nil" ),
            ( "fr", "«Mot»" )
        }

        )
        {
            var preview = SourceTypography.Preview( source, 0, 0, new()
            {
                Scope = TypographyScope.CurrentHtml,
                Language = language,
                SmartQuotes = true
            }, ct: TestContext.Current.CancellationToken );
            var xml = XDocument.Parse( preview.After );
            Assert.True( xml.Descendants().Single( element => ( string? ) element.Attribute( "lang" ) == ( language == "en" ? "en-US" : language ) ).Value == expected );
            Assert.True( preview.Changes.All( change => change.Language.StartsWith( language, StringComparison.Ordinal ) ) );
            Assert.True( preview.After.Contains( "title='&quot;attribute&quot;'", StringComparison.Ordinal ) && preview.After.Contains( "<em id='em'>", StringComparison.Ordinal ) );
            Assert.True( preview.After.Contains( "<p lang=''>\"Unknown\"</p>", StringComparison.Ordinal ) );
        }

        var configured = SourceTypography.Preview( source, 0, 0, new()
        {
            Scope = TypographyScope.CurrentHtml,
            Language = "fr",
            SmartQuotes = true,
            Quotes = QuoteConvention.English
        }, ct: TestContext.Current.CancellationToken );
        Assert.True( configured.After.Contains( "<p lang='fr'>“Mot”</p>", StringComparison.Ordinal ) );
    }

    [ Fact( DisplayName = "Nonbreaking word rules cross inline markup and zero-width page markers while protecting note labels code and other languages" ) ]
    public void ProtectsNonbreakingWords()
    {
        var source = NoteSource( "<p lang='sr-Latn'>u<span id='page' role='doc-pagebreak' aria-label='3'></span> <em id='word'>gradu</em> i selu " + "<a id='ref' role='doc-noteref' href='#note'>u label</a> u kraju <code>u kodu</code><span lang='en'>u town</span></p>" + "<aside id='note' role='doc-footnote'><p lang='sr-Latn'>u belešci</p><a role='doc-backlink' href='#ref'>u label</a></aside>" );
        var preview = SourceTypography.Preview( source, 0, 0, new()
        {
            Scope = TypographyScope.CurrentHtml,
            Language = "sr",
            BindWords = true,
            NonbreakingWords = [ "u" ]
        }, ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( preview.After );
        Assert.True( preview.Changes.Length == 3 && preview.Changes.All( change => change.After == "\u00A0" ) );
        Assert.True( ListElement( xml, "word" ).Value == "gradu" && ListElement( xml, "ref" ).Value == "u label" );
        Assert.Equal( "u\u00A0belešciu label", ListElement( xml, "note" ).Value );
        Assert.True( preview.After.Contains( "<code>u kodu</code><span lang='en'>u town</span>", StringComparison.Ordinal ) );
        Assert.True( preview.After.Contains( "<span id='page' role='doc-pagebreak' aria-label='3'></span>", StringComparison.Ordinal ) );
    }

    [ Fact( DisplayName = "NFC OCR and soft-hyphen passes retain inline IDs comments opaque content and exact unrelated source" ) ]
    public void PreservesInlineMarkup()
    {
        var source = XhtmlSource( "<p lang='sr'>c<strong id='accent'>\u030C</strong> <em id='ocr'>r</em>n po&#xAD;red &amp; 😀</p>" + "<!-- exact --><pre>c\u030C rn po\u00ADred</pre><p lang='en'>rn</p><p lang='sr'>r<img alt='rn'/>n</p>" );
        source = source.Replace( "</head>", "<style><![CDATA[p::after { content: 'rn'; }]]></style></head>", StringComparison.Ordinal );
        var preview = SourceTypography.Preview( source,
            0,
            0,
            new()
            {
                Scope = TypographyScope.CurrentHtml,
                Language = "sr",
                NormalizeDiacritics = true,
                RemoveSoftHyphens = true,
                Substitutions = [ new( "rn", "m" ) ]
            },
            ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( preview.After, LoadOptions.PreserveWhitespace );
        Assert.True( xml.Descendants().First( element => element.Name.LocalName == "p" ).Value == "č m pored & 😀", "Unexpected corrected source: " + preview.After );
        Assert.True( ListElement( xml, "accent" ).Value == "" && ListElement( xml, "ocr" ).Value == "m" );
        Assert.True( preview.Changes.Select( change => change.Rule ).SequenceEqual( new[]
        {
            TypographyRule.Diacritics, TypographyRule.Substitution, TypographyRule.SoftHyphen
        } ) );
        Assert.EndsWith( "<!-- exact --><pre>c\u030C rn po\u00ADred</pre><p lang='en'>rn</p><p lang='sr'>r<img alt='rn'/>n</p></body></html>", preview.After, StringComparison.Ordinal );
        Assert.Contains( "<![CDATA[p::after { content: 'rn'; }]]>", preview.After, StringComparison.Ordinal );
    }

    [ Fact( DisplayName = "A backward typography selection maps through all passes and cannot change surrounding author text" ) ]
    public void KeepsSelectionDirection()
    {
        var source = XhtmlSource( "<p lang='en'>\"Outside\" c\u030C rn co\u00ADpy \"After\"</p>" );
        var start = source.IndexOf( "c\u030C", StringComparison.Ordinal );
        var end = source.IndexOf( " \"After\"", StringComparison.Ordinal );
        var options = new TypographyOptions
        {
            Language = "en",
            NormalizeDiacritics = true,
            RemoveSoftHyphens = true,
            Substitutions = [ new( "rn", "m" ) ],
            SmartQuotes = true
        };
        var preview = SourceTypography.Preview( source, end, start, options, ct: TestContext.Current.CancellationToken );
        var result = preview.Result( end, start );
        Assert.True( result.Anchor > result.Active && result.Text[ result.Active .. result.Anchor ] == "č m copy" );
        Assert.True( result.Text.Contains( "\"Outside\"", StringComparison.Ordinal ) && result.Text.Contains( "\"After\"", StringComparison.Ordinal ) );
        var again = SourceTypography.Preview( result.Text, result.Anchor, result.Active, options, ct: TestContext.Current.CancellationToken );
        Assert.True( again.Changes.IsEmpty && again.After == result.Text );
    }

    [ Fact( DisplayName = "Typography rejects ambiguous options entity and surrogate boundaries semantic character targets and cancelled work" ) ]
    public void RefusesUnsafeChanges()
    {
        var source = NoteSource( "<p lang='en'>A&amp;😀B<a id='ref' role='doc-noteref' href='#note'>1</a></p><aside id='note' role='doc-footnote'>Note</aside>" );
        var options = new TypographyOptions
        {
            Scope = TypographyScope.CurrentHtml,
            Language = "en",
            SmartQuotes = true
        };
        SourceRejected( () => SourceTypography.Preview( source, 0, 0, new(), ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => SourceTypography.Preview( source, 0, 0, options with
        {
            Language = ""
        }, ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => SourceTypography.Preview( XhtmlSource( "<p>\"Unknown\"</p>" ), 0, 0, options with
        {
            Language = "xx"
        }, ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => SourceTypography.Preview( source, 0, 0, options with
        {
            Substitutions = [ new( "", "x" ) ]
        }, ct: TestContext.Current.CancellationToken ) );
        var entity = source.IndexOf( "&amp;", StringComparison.Ordinal ) + 2;
        SourceRejected( () => SourceTypography.Preview( source, entity, entity + 1, options with
        {
            Scope = TypographyScope.Selection
        }, ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => SourceCharacters.Insert( source, entity, entity, AuthorCharacter.NonbreakingSpace, ct: TestContext.Current.CancellationToken ) );
        var surrogate = source.IndexOf( "😀", StringComparison.Ordinal ) + 1;
        SourceRejected( () => SourceCharacters.Insert( source, surrogate, surrogate, AuthorCharacter.SoftHyphen, ct: TestContext.Current.CancellationToken ) );
        var referenceOffset = source.IndexOf( ">1</a>", StringComparison.Ordinal ) + 1;
        SourceRejected( () => SourceCharacters.Insert( source, referenceOffset, referenceOffset, AuthorCharacter.NonbreakingSpace, ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => SourceTypography.ParseSubstitutions( "invalid rule" ) );
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        try
        {
            SourceTypography.Preview( source, 0, 0, options, cancellation.Token );
            Assert.Fail( "Typography ignored cancellation" );
        }
        catch ( OperationCanceledException )
        {
        }
    }
}
