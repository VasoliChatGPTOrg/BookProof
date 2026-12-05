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
        // Issue #451 (preview exact before/after and warnings; output-only by default, explicit apply and Undo; unchanged EPUB): a
        // whole-Revision preview reads copies of every content document with its valid drafts and changes nothing; a word that markup
        // splits is one change, foreign words are listed as left as written, and the accepted changes are written as one undo step
        // while the Original keeps its bytes.
        await Test( "A Revision text normalization previews every document, keeps a word split by markup as one change and applies the accepted changes as one undo step",
            CheckRevisionNormalization );
        // Issue #451 (malformed encodings; stale and invalid input): an invalid draft refuses the preview unchanged, a preview of another
        // session or of a document changed since is refused unwritten, and a cancelled apply writes nothing.
        await Test( "A Revision text normalization refuses an invalid draft, a stale or foreign preview and a cancelled apply without a change",
            CheckRevisionNormalizationRefusals );
        // Issue #451 (encoding at import with valid declared/auto handling; malformed encodings): an unknown declared encoding is a
        // localized refusal of the file rather than an unlocalized framework error or a silent reinterpretation.
        await Test( "A document that declares an unknown encoding is refused in the interface language", CheckUnknownDeclaredEncoding );
    }

    /// <summary>
    /// A session whose Original holds one Cyrillic chapter and whose Revision holds two: the first with a word that markup splits
    /// and a foreign word, the second with plain Serbian text, both declared Serbian.
    /// </summary>
    private static Task<EditingSession> NormalizationSession() => ChapterSession( ( "a.xhtml", "<p lang='sr'>Љубав</p>" ),
        ( "a.xhtml", "<p lang='sr'>Љубав и <i>Шекспир</i>ова драма, мысль</p>" ), ( "b.xhtml", "<p lang='sr'>Ђорђе чита</p>" ) );

    private async Task CheckRevisionNormalization()
    {
        var drafted = await WithRevisionDraft( NormalizationSession(), "b.xhtml", "чита", "чита књигу" );
        var ( session, draft ) = ( drafted.Session, drafted.Draft );
        var preview = await session.PreviewTextNormalizationAsync( new( TextNormalizationKind.CyrillicToLatin ) );
        Check( preview.Changes.Select( change => ( change.Path, change.Before, change.After ) ).SequenceEqual(
            [ ( "a.xhtml", "Љубав", "Ljubav" ),
                ( "a.xhtml", "и", "i" ),
                ( "a.xhtml", "Шекспир</i>ова", "Šekspir</i>ova" ),
                ( "a.xhtml", "драма", "drama" ),
                ( "b.xhtml", "Ђорђе", "Đorđe" ),
                ( "b.xhtml", "чита", "čita" ),
                ( "b.xhtml", "књигу", "knjigu" ) ] ),
            "The preview did not list each word of both documents and the valid draft once: "
                + string.Join( " | ", preview.Changes.Select( change => change.Before + " → " + change.After ) ) );
        Check( preview.Changes[ 2 ].Edits.Length == 2 && preview.Notes.Single() is { Path: "a.xhtml", Text: "мысль" } note
            && note.Reason == ErrorText.TransliterationOutsideAlphabet && preview.Documents[ 1 ].Before == draft && preview.ChangedDocuments == 2,
            "The split word was not one change, or the foreign word was not listed with its reason" );
        Check( drafted.Unchanged, "The preview changed a book, a draft or the history" );

        var selection = PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>.All( preview ).Reject( 2 );
        var comparison = selection.Compare( 3, 4 );
        Check( comparison.Before.Substring( comparison.BeforeChange.Offset, comparison.BeforeChange.Length ) == "Шекспир</i>ова"
            && comparison.After.Substring( comparison.AfterChange.Offset, comparison.AfterChange.Length ) == "Šekspir</i>ova" && !selection.Compare( 2, 0 ).Accepted,
            "The compare did not show the accepted change where the rejected one left its text" );
        var written = await session.ApplyPreparationAsync( preview, selection.Accepted );
        Check( written.Select( file => file.Path ).SequenceEqual( [ "a.xhtml", "b.xhtml" ] )
            && RevisionHolds( session, "a.xhtml", "<p lang='sr'>Ljubav и <i>Šekspir</i>ova drama, мысль</p>" ) && RevisionHolds( session, "b.xhtml", "<p lang='sr'>Đorđe čita knjigu</p>" ),
            "Apply did not write exactly the accepted changes: " + session.Project.After!.GetDocumentSource( "a.xhtml" ) );
        // The valid draft the preview read is committed as its own step first, so one Undo takes back exactly the normalization.
        Check( OriginalKeptAfter( session, drafted.Original, 2 ), "Apply was not one step, or the Original changed" );
        await session.UndoAsync();
        Check( session.Project.After!.GetDocumentSource( "a.xhtml" ) == preview.Documents[ 0 ].Before && session.Project.After!.GetDocumentSource( "b.xhtml" ) == draft && session.CanUndo,
            "Undo did not restore both documents as the preview read them in one step" );

        var again = await session.PreviewTextNormalizationAsync( new( TextNormalizationKind.CyrillicToLatin ) );
        Check( again.Changes.Select( change => change.After ).SequenceEqual( preview.Changes.Select( change => change.After ) ), "The same Revision gave another preview" );
    }

    private async Task CheckRevisionNormalizationRefusals()
    {
        var session = await NormalizationSession();
        var ( original, revision ) = BookSnapshots( session );
        var invalid = ReplaceRevisionDraftText( session, "a.xhtml", "</html>", "</html><broken>" );
        var broken = invalid.Draft;
        Check( await TransformRefusal( () => session.PreviewTextNormalizationAsync( new( TextNormalizationKind.CyrillicToLatin ) ) )
                == ErrorText.Format( ErrorText.FixOrDiscardTheInvalidDraftOf, "a.xhtml" ) && invalid.Draft == broken && SameBooks( session, original, revision ),
            "An invalid draft did not refuse the preview, or it was changed" );
        invalid.Discard();

        var preview = await session.PreviewTextNormalizationAsync( new( TextNormalizationKind.CyrillicToLatin ) );
        var foreign = await ( await NormalizationSession() ).PreviewTextNormalizationAsync( new( TextNormalizationKind.CyrillicToLatin ) );
        var loose = TextNormalization.Preview( [ .. preview.Documents.Select( document => new TransformSource( document.Path, document.Before ) ) ], preview.Options, null );
        Check( await TransformRefusal( () => session.ApplyPreparationAsync( foreign, [ 1 ] ) ) == ErrorText.SourceTransformationChanged
            && await TransformRefusal( () => session.ApplyPreparationAsync( loose, [ 1 ] ) ) == ErrorText.SourceTransformationChanged && !session.CanUndo,
            "Another session's preview, or a preview of loose sources, was applied" );

        var canceled = new CancellationToken( canceled: true );
        Check( await TransformCanceled( () => session.ApplyPreparationAsync( preview, [ 1 ], canceled ) )
            && await TransformCanceled( () => session.PreviewTextNormalizationAsync( new( TextNormalizationKind.AsciiFolding ), canceled ) ) && !session.CanUndo,
            "A cancelled preview or apply ran to its end" );

        var buffer = ReplaceRevisionDraftText( session, "b.xhtml", "чита", "пише" );
        Check( await TransformRefusal( () => session.ApplyPreparationAsync( preview, [ 1, 5 ] ) ) == ErrorText.SourceTransformationChanged && buffer.Modified
            && !session.CanUndo && SameBooks( session, original, revision ),
            "A preview of a document changed since was applied" );
    }

    private async Task CheckUnknownDeclaredEncoding()
    {
        var bytes = System.Text.Encoding.ASCII.GetBytes( "<?xml version='1.0' encoding='x-bookproof-unknown'?><html xmlns='http://www.w3.org/1999/xhtml'><body><p>a</p></body></html>" );
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn-RS" );
            try
            {
                await Book.LoadBytesAsync( "unknown.xhtml", bytes );
                throw new CheckFailedException( "A document in an unknown encoding was imported" );
            }
            catch ( InvalidDataException refused )
            {
                Check( refused.Message == ErrorText.Format( ErrorText.UnknownDeclaredEncoding, "x-bookproof-unknown" ) && refused.Message.Contains( "kodnu stranu", StringComparison.Ordinal ),
                    "The unknown encoding was refused with: " + refused.Message );
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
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
