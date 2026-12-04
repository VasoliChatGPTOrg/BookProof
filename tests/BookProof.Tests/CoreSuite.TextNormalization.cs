using System.Globalization;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task TextNormalizationChecks()
    {
        // Issue #451 (Serbian script transformation): every letter of both alphabets converts and converts back, so a book can change
        // script without losing a letter, and the capitals of lj, nj and dž follow the case of the text around them.
        await Test( "Serbian transliteration converts all thirty letters both ways and writes digraph capitals in context", CheckSerbianAlphabet );
        // Issue #451 (Serbian script transformation): Latin lj, nj and dž are two letters where a prefix meets a root; the documented list
        // decides known words, and an undecided pair after such a prefix is converted as one letter but reported instead of guessed silently.
        await Test( "Latin to Cyrillic transliteration follows the digraph exception list and reports undecided prefix digraphs", CheckDigraphBoundaries );
        // Issue #451 (handle quotes, Unicode and markup): code, keyboard input, sample output, variables, preformatted text, addresses and
        // Roman numerals stay in Latin letters, foreign words are listed instead of half converted, and uncertain numerals are reported.
        await Test( "Transliteration changes only Serbian prose and keeps code, addresses, Roman numerals and foreign words", CheckTransliterationScope );
        // Issue #451 (test languages): the nearest xml:lang or lang decides, and text already declared in the target script stays as written.
        await Test( "Transliteration follows the nearest language and skips text declared in the target script", CheckTransliterationLanguages );
        // Issue #451 (preserve/smart/plain punctuation; handle quotes): smart punctuation writes the marks of each text's language, pairs
        // marks across inline markup and entities, and lists the marks it cannot pair instead of guessing.
        await Test( "Smart punctuation pairs quotation marks for Serbian and English and lists marks it cannot pair", CheckSmartPunctuation );
        // Issue #451 (deterministic repeatability): every normalization gives the same result twice and under another regional format,
        // and run again on its own output it changes nothing and reports the same places.
        await Test( "Plain punctuation writes ASCII marks and every normalization repeats deterministically on its own output", CheckNormalizationRepeatability );
        // Issue #451 (opt-in lossy ASCII): ASCII spelling loses information by design, so every change carries a warning, and words
        // without an ASCII spelling stay as written and are listed.
        await Test( "ASCII folding warns on every lossy change and lists words without an ASCII spelling", CheckAsciiFolding );
        // Issue #451 (preview exact before/after; unchanged EPUB): each change names its exact source slice and nothing outside the changes
        // moves: markup, attributes, comments, entities and line endings stay byte for byte, and a letter split by markup stays unchanged.
        await Test( "Text normalization changes only text and keeps markup, attributes, comments, entities and line endings byte for byte", CheckNormalizationBytes );
        // Issue #451 (malformed input; limits; cancellation): malformed XHTML is refused with a message in the interface language, and a
        // cancelled or oversized preview fails without a result, so the source never changes.
        await Test( "Text normalization refuses malformed XHTML in the interface language, cancellation and oversized previews", CheckNormalizationRefusals );
    }

    /// <summary>The text normalizations of issue #451, each previewing a whole XHTML source.</summary>
    private static IEnumerable<( string Name, Func<string, CancellationToken, SourceCleanupPreview> Preview )> TextNormalizations() =>
    [
        ( "smart punctuation", ( text, ct ) => SourceTypography.PreviewPunctuation( text, 0, text.Length, PunctuationStyle.Smart, ct: ct ) ),
        ( "plain punctuation", ( text, ct ) => SourceTypography.PreviewPunctuation( text, 0, text.Length, PunctuationStyle.Plain, ct: ct ) ),
        ( "ASCII folding", ( text, ct ) => SourceTextTransform.PreviewAsciiFolding( text, 0, text.Length, ct ) ),
        ( "Latin to Cyrillic", ( text, ct ) => SerbianTransliteration.Preview( text, 0, text.Length, true, false, ct ) ),
        ( "Cyrillic to Latin", ( text, ct ) => SerbianTransliteration.Preview( text, 0, text.Length, false, false, ct ) )
    ];

    private Task CheckSerbianAlphabet()
    {
        const string cyrillic = "абвгдђежзијклљмнњопрстћуфхцчџш АБВГДЂЕЖЗИЈКЛЉМНЊОПРСТЋУФХЦЧЏШ";
        const string latin = "abvgdđežzijklljmnnjoprstćufhcčdžš ABVGDĐEŽZIJKLLJMNNJOPRSTĆUFHCČDŽŠ";
        var source = XhtmlSource( $"<p lang='sr'>{cyrillic}</p>" );
        var toLatin = SerbianTransliteration.Preview( source, 0, source.Length, false, false );
        Check( toLatin.After == XhtmlSource( $"<p lang='sr'>{latin}</p>" ), "The Cyrillic alphabet was not spelled in Latin: " + toLatin.After );
        var backToCyrillic = SerbianTransliteration.Preview( toLatin.After, 0, toLatin.After.Length, true, false ).After;
        Check( backToCyrillic == source, "The Latin alphabet did not convert back: " + backToCyrillic );

        var capitals = XhtmlSource( "<p lang='sr'>ЉУБАВ Љубав КОЊ Коњ ЏЕП Џеп</p><p lang='sr'>Љ. Ристић</p><h1 lang='sr'>Љ. РИСТИЋ</h1>" );
        var spelled = SerbianTransliteration.Preview( capitals, 0, capitals.Length, false, false ).After;
        Check( spelled.Contains( "<p lang='sr'>LJUBAV Ljubav KONJ Konj DŽEP Džep</p><p lang='sr'>Lj. Ristić</p><h1 lang='sr'>LJ. RISTIĆ</h1>", StringComparison.Ordinal ),
            "Digraph capitals ignored the case around them: " + spelled );

        var forms = XhtmlSource( "<p lang='sr'>ǈubav ǅep ǋegoš rȕka</p>" );
        var cyrillicForms = SerbianTransliteration.Preview( forms, 0, forms.Length, true, false ).After;
        Check( cyrillicForms.Contains( "<p lang='sr'>Љубав Џеп Његош ру\u030Fка</p>", StringComparison.Ordinal ), "Digraph letters or accents were lost: " + cyrillicForms );
        var latinForms = SerbianTransliteration.Preview( cyrillicForms, 0, cyrillicForms.Length, false, false ).After;
        Check( latinForms.Contains( "Ljubav Džep Njegoš rȕka", StringComparison.Ordinal ), "Accented letters did not convert back: " + latinForms );
        return Task.CompletedTask;
    }

    private Task CheckDigraphBoundaries()
    {
        var source = XhtmlSource( "<p lang='sr-Latn'>nadživeti odživeti podžanr injekcija konjugacija konjunkcija Tanjug vanjezički " +
            "konj panj inje odžak nadžak vanjski nadžnjeti Vanja ljubav</p>" );
        var preview = SerbianTransliteration.Preview( source, 0, source.Length, true, false );
        Check( preview.After.Contains( "надживети одживети поджанр инјекција конјугација конјункција Танјуг ванјезички коњ пањ иње оџак наџак вањски наџњети Вања љубав",
            StringComparison.Ordinal ), "The digraph exceptions were not applied: " + preview.After );
        var reported = preview.Changes.Where( change => change.Warning is not null ).ToArray();
        Check( reported.Select( change => change.Before ).SequenceEqual( [ "nadžnjeti", "Vanja" ] ) &&
            reported.All( change => change.Warning == ErrorText.TransliterationAmbiguousDigraph ), "Undecided digraphs were not reported" );
        Check( preview.Unchanged.IsEmpty && preview.Changes.All( change => change.Description == ErrorText.SerbianTransliterationChange ) );
        return Task.CompletedTask;
    }

    private Task CheckTransliterationScope()
    {
        const string protectedText = " B92 Washington <code>ljubav</code> <kbd>nj</kbd> <samp>dž</samp> <var>lj</var> www.primer.rs/ljubav";
        var source = XhtmlSource( "<p lang='sr'>Luj XIV, Petar I je, Jovan M. Jovanović, I tada RAT I MIR. Reč<sup>1</sup>" + protectedText +
            " i pera@primer.rs</p><pre lang='sr'>ljubav</pre>" );
        var preview = SerbianTransliteration.Preview( source, 0, source.Length, true, false );
        Check( preview.After == XhtmlSource( "<p lang='sr'>Луј XIV, Петар I је, Јован М. Јовановић, И тада РАТ И МИР. Реч<sup>1</sup>" + protectedText +
            " и pera@primer.rs</p><pre lang='sr'>ljubav</pre>" ), "Protected text was transliterated: " + preview.After );
        Check( preview.Changes.Where( change => change.Warning == ErrorText.TransliterationPossibleRomanNumeral ).Select( change => change.Before ).SequenceEqual( [ "M", "I" ] ),
            "Words that may be Roman numerals were not reported" );
        Check( preview.Unchanged.Select( place => place.Before ).SequenceEqual( [ "B92", "Washington" ] ) &&
            preview.Unchanged.All( place => place.Warning == ErrorText.TransliterationOutsideAlphabet && place.After == place.Before &&
                source.Substring( place.Start, place.Length ) == place.Before ),
            "Foreign words were not listed as unchanged" );
        Check( SerbianTransliteration.Preview( preview.After, 0, preview.After.Length, false, false ).After == source, "The Cyrillic text did not convert back" );
        return Task.CompletedTask;
    }

    private Task CheckTransliterationLanguages()
    {
        var latin = XhtmlSource( "<p lang='sr-Cyrl'>Ljubav</p><p lang='sr-Latn-RS'>ljubav</p><p lang='en'>ljubav</p><p>ljubav</p>" +
            "<p lang='sr'>Reč <span lang='en'>love</span> <span xml:lang='sr-Latn'>ljubav</span></p>" );
        var declared = SerbianTransliteration.Preview( latin, 0, latin.Length, true, false ).After;
        Check( declared == XhtmlSource( "<p lang='sr-Cyrl'>Ljubav</p><p lang='sr-Latn-RS'>љубав</p><p lang='en'>ljubav</p><p>ljubav</p>" +
            "<p lang='sr'>Реч <span lang='en'>love</span> <span xml:lang='sr-Latn'>љубав</span></p>" ), "The nearest language was not followed: " + declared );
        var unspecified = SerbianTransliteration.Preview( latin, 0, latin.Length, true, true ).After;
        Check( unspecified.Contains( "<p>љубав</p>", StringComparison.Ordinal ) && unspecified.Contains( "<p lang='en'>ljubav</p>", StringComparison.Ordinal ) );

        var cyrillic = XhtmlSource( "<p lang='sr-Latn'>Љубав</p><p lang='sr-Cyrl'>Љубав</p>" );
        Check( SerbianTransliteration.Preview( cyrillic, 0, cyrillic.Length, false, false ).After == XhtmlSource( "<p lang='sr-Latn'>Љубав</p><p lang='sr-Cyrl'>Ljubav</p>" ),
            "Text declared in the target script was converted" );
        return Task.CompletedTask;
    }

    private Task CheckSmartPunctuation()
    {
        const string head = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>\"Naslov\" -- 'x'</title></head><body>";
        const string tail = "<p lang='sr'>Visok je 6\" i \"tek tako</p><p lang='ja'>\"x\" it's</p>";
        var source = head + "<p lang='sr-Latn' title='\"atribut\"'>\"Rekao je 'zdravo' i otišao\" -- rekao je... O'Nil</p>" +
            "<p lang='en'>&quot;Don't say <em>'no'</em>,&quot; she said... The '90s---gone.</p>" +
            "<p lang='sr'>„Već je \"ovde\" bio“ <!-- \"komentar\" --> <code>\"kod\"</code></p>" + tail + "<p>\"Da\"</p></body></html>";
        var preview = SourceTypography.PreviewPunctuation( source, 0, source.Length, PunctuationStyle.Smart, "sr" );
        Check( preview.After == head + "<p lang='sr-Latn' title='\"atribut\"'>„Rekao je ‚zdravo‘ i otišao“ – rekao je… O’Nil</p>" +
            "<p lang='en'>“Don’t say <em>‘no’</em>,” she said… The ’90s—gone.</p>" +
            "<p lang='sr'>„Već je „ovde“ bio“ <!-- \"komentar\" --> <code>\"kod\"</code></p>" + tail.Replace( "it's", "it’s", StringComparison.Ordinal ) +
            "<p>„Da“</p></body></html>", "Smart punctuation was wrong: " + preview.After );
        Check( preview.Changes.Any( change => change.Before == "&quot;" && change.After == "“" ) &&
            preview.Changes.All( change => source.Substring( change.Start, change.Length ) == change.Before && change.Warning is null ) );
        Check( preview.Unchanged.Select( place => place.Warning ).SequenceEqual( [ ErrorText.PunctuationUnpairedQuote, ErrorText.PunctuationUnpairedQuote,
            ErrorText.PunctuationUnknownQuoteConvention, ErrorText.PunctuationUnknownQuoteConvention ] ) &&
            preview.Unchanged.All( place => place.Before == "\"" && source.Substring( place.Start, place.Length ) == "\"" ),
            "Unpaired marks were not listed" );

        var withoutLanguage = XhtmlSource( "<p>\"Da\"</p>" );
        Check( SourceTypography.PreviewPunctuation( withoutLanguage, 0, withoutLanguage.Length, PunctuationStyle.Smart ) is { Changes.Count: 0 } unknown &&
            unknown.Unchanged.Length == 2 && unknown.After == withoutLanguage,
            "Quotation marks were guessed for text without a language" );
        return Task.CompletedTask;
    }

    private async Task CheckNormalizationRepeatability()
    {
        var typographic = XhtmlSource( "<p lang='sr'>„Rekao je ‚da‘“ – i… — kraj ’90. «Fin» ‹x›</p>" );
        var plain = SourceTypography.PreviewPunctuation( typographic, 0, typographic.Length, PunctuationStyle.Plain );
        Check( plain.After == XhtmlSource( "<p lang='sr'>\"Rekao je 'da'\" - i... - kraj '90. \"Fin\" 'x'</p>" ), "Plain punctuation was wrong: " + plain.After );
        Check( plain.Changes.All( change => change.Description == ErrorText.PlainPunctuationChange ) );
        Check( SourceTypography.PreviewPunctuation( typographic, 0, typographic.Length, PunctuationStyle.Preserve ) is { Changes.Count: 0 } preserved &&
            preserved.After == typographic );

        var source = XhtmlSource( "<p lang='sr'>\"Rekao je 'da'\" -- 6\" i... O'Nil</p><p lang='en'>\"Yes,\" 'no' it's</p>" +
            "<p lang='sr'>Đorđe Ђорђе LJUBAV ǈubav Washington</p>" );
        foreach ( var ( name, preview ) in TextNormalizations() )
        {
            var first = preview( source, CancellationToken.None );
            var again = await UnderCulture( CultureInfo.GetCultureInfo( "tr-TR" ), () => Task.FromResult( preview( source, CancellationToken.None ) ) );
            Check( again.After == first.After && again.Changes.SequenceEqual( first.Changes ) && again.Unchanged.SequenceEqual( first.Unchanged ),
                $"{name} was not deterministic" );
            var repeated = preview( first.After, CancellationToken.None );
            Check( repeated.After == first.After && repeated.Changes.Count == 0,
                $"{name} changed its own output: " +
                string.Join( ", ", repeated.Changes.Select( change => change.Before + ">" + change.After ) ) );
            Check( repeated.Unchanged.Select( place => ( place.Before, place.Warning ) ).SequenceEqual( first.Unchanged.Select( place => ( place.Before, place.Warning ) ) ),
                $"{name} reported other places on its own output" );
        }
    }

    private Task CheckAsciiFolding()
    {
        var source = XhtmlSource( "<p lang='sr'>Đorđe ĐORĐE Šćepan Ærø Straße čovek <em>Ž</em>ivot ﬁne Ђорђе <code>đak</code> https://primer.rs/đak</p>" );
        var preview = SourceTextTransform.PreviewAsciiFolding( source, 0, source.Length );
        Check( preview.After == XhtmlSource( "<p lang='sr'>Djordje DJORDJE Scepan Aero Strasse covek <em>Z</em>ivot fine Ђорђе <code>đak</code> https://primer.rs/đak</p>" ),
            "ASCII folding was wrong: " + preview.After );
        Check( preview.Changes.Count == 8 && preview.Changes.All( change => change.Warning == ErrorText.AsciiFoldingLossy && change.Description == ErrorText.AsciiFoldingChange ),
            "A lossy change had no warning" );
        Check( preview.Unchanged.Single() is { Before: "Ђорђе" } unfoldable && unfoldable.Warning == ErrorText.AsciiFoldingNoSpelling );
        return Task.CompletedTask;
    }

    private Task CheckNormalizationBytes()
    {
        const string head = "<?xml version='1.0' encoding='utf-8'?>\r\n<html xmlns='http://www.w3.org/1999/xhtml' lang='sr-Latn'>" +
            "<head><title>ljubav \"x\"</title></head>\r\n<body>";
        var source = head + "<p class='ljubav' title=\"'dž'\">&#x161;uma &amp; <img alt='ljubav' src='a.png'/>njiva<!-- ljubav --> \"<b>reč</b>\"\r\n" +
            "L<em>j</em>ubav Lju<!-- x -->bav</p></body></html>";
        var cyrillic = SerbianTransliteration.Preview( source, 0, source.Length, true, false );
        Check( cyrillic.After == head + "<p class='ljubav' title=\"'dž'\">шума &amp; <img alt='ljubav' src='a.png'/>њива<!-- ljubav --> \"<b>реч</b>\"\r\n" +
            "L<em>j</em>ubav Љу<!-- x -->бав</p></body></html>", "Transliteration changed more than text: " + cyrillic.After );
        Check( cyrillic.Changes.Select( change => change.Before ).SequenceEqual( [ "&#x161;uma", "njiva", "reč", "Lju", "bav" ] ), "The changes did not name their exact source" );
        Check( cyrillic.Unchanged.Single() is { Before: "L<em>j</em>ubav" } split && split.Warning == ErrorText.TextChangeSplitByMarkup );

        var quoted = SourceTypography.PreviewPunctuation( source, 0, source.Length, PunctuationStyle.Smart );
        Check( quoted.After == source.Replace( "\"<b>reč</b>\"", "„<b>reč</b>“", StringComparison.Ordinal ), "Smart punctuation changed more than text: " + quoted.After );
        foreach ( var ( name, preview ) in TextNormalizations() )
        {
            var result = preview( source, CancellationToken.None );
            Check( SplicesExactly( result ) && result.Changes.All( change => !change.Before.Contains( '<' ) ) && result.After.StartsWith( head, StringComparison.Ordinal ),
                $"{name} changed bytes outside its listed changes" );
        }
        return Task.CompletedTask;
    }

    /// <summary>Whether the preview's result is its source with exactly the listed changes spliced in, each at the source slice it names.</summary>
    private static bool SplicesExactly( SourceCleanupPreview preview )
    {
        var rebuilt = new StringBuilder();
        var consumed = 0;
        foreach ( var change in preview.Changes )
        {
            if ( change.Start < consumed || preview.Before.Substring( change.Start, change.Length ) != change.Before )
                return false;
            rebuilt.Append( preview.Before, consumed, change.Start - consumed ).Append( change.After );
            consumed = change.Start + change.Length;
        }
        return rebuilt.Append( preview.Before, consumed, preview.Before.Length - consumed ).ToString() == preview.After;
    }

    private Task CheckNormalizationRefusals()
    {
        const string malformed = "<html xmlns='http://www.w3.org/1999/xhtml'><body><p lang='sr'>ljubav</b></body></html>";
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn-RS" );
            var ( line, column ) = ParseError( malformed );
            foreach ( var ( name, preview ) in TextNormalizations() )
            {
                try
                {
                    preview( malformed, CancellationToken.None );
                    throw new CheckFailedException( $"{name} accepted malformed XHTML" );
                }
                catch ( InvalidDataException error )
                {
                    Check( error.Message == ErrorText.Format( ErrorText.TextChangeNeedsWellFormedXhtml, line, column ) &&
                        error.Message.Contains( "nije ispravno formiran", StringComparison.Ordinal ),
                        $"{name} refused malformed XHTML with: {error.Message}" );
                }
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }

        var source = XhtmlSource( "<p lang='sr'>\"ljubav\" -- Đorđe</p>" );
        foreach ( var ( name, preview ) in TextNormalizations() )
        {
            try
            {
                preview( source, new CancellationToken( true ) );
                throw new CheckFailedException( $"{name} ignored cancellation" );
            }
            catch ( OperationCanceledException )
            {
            }
        }

        var oversized = XhtmlSource( "<p>" + new string( '…', 250_001 ) + "</p>" );
        try
        {
            SourceTypography.PreviewPunctuation( oversized, 0, oversized.Length, PunctuationStyle.Plain );
            throw new CheckFailedException( "A preview over the change limit was accepted" );
        }
        catch ( InvalidDataException error )
        {
            Check( error.Message == ErrorText.TypographyChangeLimit );
        }
        return Task.CompletedTask;

        static ( int Line, int Column ) ParseError( string text )
        {
            try
            {
                XDocument.Parse( text );
            }
            catch ( System.Xml.XmlException error )
            {
                return ( error.LineNumber, error.LinePosition );
            }
            throw new CheckFailedException( "The malformed sample parsed" );
        }
    }
}
