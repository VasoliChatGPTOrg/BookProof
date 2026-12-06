namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task TextTransforms()
    {
        await Test( "Sentence case follows Serbian digraphs across inline tags", CheckSentenceCase ).ConfigureAwait( false );
        await Test( "OCR line-wrap review distinguishes likely joins, compounds and soft hyphens", CheckDehyphenation ).ConfigureAwait( false );
        await Test( "Serbian transliteration respects digraph cases lexical exceptions and declared foreign spans", CheckSerbianTransliteration ).ConfigureAwait( false );
        await Test( "Confusable corrections apply only approved characters in the effective language", CheckConfusableSelection ).ConfigureAwait( false );
        await Test( "Mixed-script findings explain exact source ranges and leave foreign words and identifiers untouched", CheckMixedScripts ).ConfigureAwait( false );
        await Test( "Repeated text diagnostics report both adjacent ranges and protect code examples", CheckRepeatedText ).ConfigureAwait( false );
        await Test( "Canonical normalization preserves IDs links and code examples", CheckNormalization ).ConfigureAwait( false );
        // Issue #315 (replace-all-proof): matching proofing findings are replaced together, and overlapping suggestions are
        // refused before any edit is applied.
        await Test( "Batch proofing replacement refuses overlapping suggestions before applying edits", RefuseOverlappingProofingReplacements ).ConfigureAwait( false );
        await Test( "Ligature proofing accepts untagged text without book metadata and preserves explicit language exceptions", CheckLigatureLanguageFallback ).ConfigureAwait( false );
        await Test( "Content language inventory records explicit inherited and unknown text ranges", CheckContentLanguages ).ConfigureAwait( false );
        await Test( "Unicode whitespace cleanup keeps nonbreaking space and CSS-defined preservation when requested", CheckWhitespace ).ConfigureAwait( false );
    }

    private Task RefuseOverlappingProofingReplacements()
    {
        var source = XhtmlSource( "<p>First ﬀ.</p>" );
        var diagnostics = ProofingRun.Inspect( "book.xhtml", source, 0, source.Length, "en", new() );
        var sources = new Dictionary<string, string>
        {
            [ "book.xhtml" ] = source
        };
        try
        {
            ProofingRun.PrepareReplacements( sources, [ diagnostics.Single(), diagnostics.Single() ] );
            throw new CheckFailedException( "Overlapping proofing suggestions were accepted" );
        }
        catch ( BookOperationRefusedException )
        {
            Check( sources[ "book.xhtml" ] == source );
        }
        return Task.CompletedTask;
    }

    private Task CheckLigatureLanguageFallback()
    {
        var source = XhtmlSource( "<p>Oﬃce <span lang='fr'>ﬂeur</span> <span lang='bad_tag'>ﬁ</span></p>" );
        var preview = SourceTextTransform.PreviewProofingLigatures( source, 0, source.Length, null );
        Check( preview.Changes.Count == 1 );
        Check( preview.After == source.Replace( "Oﬃce", "Office", StringComparison.Ordinal ) );
        return Task.CompletedTask;
    }

    private Task CheckSentenceCase()
    {
        var source = XhtmlSource( "<p lang='sr-Latn'><em id='part'>ǆ</em>UNGLa. lJUBAV.</p>" );
        var start = source.IndexOf( "ǆ", StringComparison.Ordinal );
        var preview = SourceTextTransform.Preview( source, source.IndexOf( "</p>", StringComparison.Ordinal ), start, TextTransform.SentenceCase );
        var paragraph = XDocument.Parse( preview.After ).Descendants().Single( element => element.Name.LocalName == "p" );
        Check( paragraph.Value == "ǅungla. Ljubav." && paragraph.Elements().Single().Attribute( "id" )?.Value == "part" );
        return Task.CompletedTask;
    }

    private Task CheckNormalization()
    {
        const string decomposed = "c\u030c";
        var source = XhtmlSource( $"<p id='{decomposed}'><a href='#{decomposed}'>{decomposed}</a> <code>{decomposed}</code></p>" );
        var composed = SourceTextTransform.Preview( source, 0, source.Length, TextTransform.Compose );
        Check( composed.After.Contains( $"id='{decomposed}'", StringComparison.Ordinal ) );
        Check( composed.After.Contains( $"href='#{decomposed}'>č</a>", StringComparison.Ordinal ) && composed.After.Contains( $"<code>{decomposed}</code>", StringComparison.Ordinal ) );
        var reversed = SourceTextTransform.Preview( composed.After, 0, composed.After.Length, TextTransform.Decompose );
        Check( reversed.After == source );
        return Task.CompletedTask;
    }

    private async Task CheckWhitespace()
    {
        const string preserved = "<p style='white-space:pre-wrap'>keep   exactly</p>";
        var source = XhtmlSource( "<p>Join&#160;terms   on\nthis line</p>" + preserved + "<pre>Keep   code</pre>" );
        var book = await Html( "<p>Baseline</p>" ).ConfigureAwait( false );
        var path = book.AllDocuments.Single().Path;
        var keep = SourceTextTransform.PreviewWhitespace( source, 0, source.Length, book, path, false );
        Check( keep.After.Contains( "Join&#160;terms on this line", StringComparison.Ordinal ) );
        Check( keep.After.Contains( preserved, StringComparison.Ordinal ) && keep.After.Contains( "<pre>Keep   code</pre>", StringComparison.Ordinal ) );
        var include = SourceTextTransform.PreviewWhitespace( source, 0, source.Length, book, path, true );
        Check( include.After.Contains( "Join terms on this line", StringComparison.Ordinal ) );
    }

    private Task CheckContentLanguages()
    {
        var source = XhtmlSource( "<p lang='sr-Latn'>Jedan <em>dva</em><span xml:lang='de'>Deutsch</span><i lang=''>Unknown</i></p><p>Plain</p>" );
        var uses = ContentLanguages.Read( "book.xhtml", source );
        Check( uses.Select( use => source.Substring( use.Offset, use.Length ).Trim() ).SequenceEqual( [ "Jedan", "dva", "Deutsch", "Unknown", "Plain" ] ) );
        Check( uses.Select( use => ( use.Language, use.DeclaredOnElement ) ).SequenceEqual( [
            ( "sr-Latn", true ), ( "sr-Latn", false ), ( "de", true ), ( "", true ), ( null, false ) ] ) );
        return Task.CompletedTask;
    }

    private Task CheckRepeatedText()
    {
        const string passage = "An adjacent duplicate passage";
        var source = XhtmlSource( $"<p>{passage}</p><p>An adjacent <em>duplicate</em> passage</p><p>Different text</p><p>{passage}</p><pre>{passage}\n{passage}</pre>" );
        var match = RepeatedText.Inspect( source, 0, source.Length ).Single();
        Check( match.Preview == passage && source.Substring( match.First.Offset, match.First.Length ) == passage );
        Check( source.Substring( match.Repeated.Offset, match.Repeated.Length ) == "An adjacent <em>duplicate</em> passage" );
        return Task.CompletedTask;
    }

    private Task CheckMixedScripts()
    {
        var source = XhtmlSource( "<p lang='en'>pаssage <em>proper</em> <span lang='sr-Cyrl'>пример</span> id_pаssage <code>pаssage</code></p>" );
        var match = ScriptDiagnostics.Inspect( source, 0, source.Length ).Single();
        Check( match is { Word: "pаssage", Suggestion: "passage", Scripts: "Latn / Cyrl" } );
        Check( source.Substring( match.Range.Offset, match.Range.Length ) == match.Word );
        return Task.CompletedTask;
    }

    private Task CheckConfusableSelection()
    {
        var source = XhtmlSource( "<p lang='en'>pаssage tеxt id_pаssage <span lang='el'>pаssage</span><code>pаssage</code></p>" );
        var preview = ScriptDiagnostics.PreviewConfusables( source, 0, source.Length );
        Check( preview.Changes.Count == 2 );
        var approved = preview.SelectChanges( new HashSet<int> { preview.Changes[ 1 ].Start } );
        Check( approved.After.Contains( "pаssage text id_pаssage <span lang='el'>pаssage</span><code>pаssage</code>", StringComparison.Ordinal ) );
        return Task.CompletedTask;
    }

    private Task CheckSerbianTransliteration()
    {
        var source = XhtmlSource( "<p lang='sr'>LJUBAV Njegoš nadživeti injekcija <em>čovek</em> <span lang='en'>Language</span></p>" );
        var cyrillic = SerbianTransliteration.Preview( source, 0, source.Length, true, false );
        Check( cyrillic.After.Contains( "ЉУБАВ Његош надживети инјекција <em>човек</em> <span lang='en'>Language</span>", StringComparison.Ordinal ) );
        Check( SerbianTransliteration.Preview( cyrillic.After, 0, cyrillic.After.Length, false, false ).After == source );
        return Task.CompletedTask;
    }

    private Task CheckDehyphenation()
    {
        var source = XhtmlSource( "<p>exam-\nple and well-\nknown co\u00adpy</p><pre>exam-\nple</pre>" );
        var wrap = OcrHyphenation.Preview( source, 0, source.Length, false );
        Check( wrap.Changes.Count == 1 && wrap.After.Contains( "<p>example and well-\nknown co\u00adpy</p><pre>exam-\nple</pre>", StringComparison.Ordinal ) );
        var soft = OcrHyphenation.Preview( source, 0, source.Length, true );
        Check( soft.Changes.Count == 1 && soft.After == source.Replace( "co\u00adpy", "copy", StringComparison.Ordinal ) );
        return Task.CompletedTask;
    }
}
