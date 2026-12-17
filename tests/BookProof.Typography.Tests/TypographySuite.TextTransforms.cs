using System.Xml.Linq;
using Xunit;

namespace Vipl.BookProof.Typography.Tests;

// #650 and #667. Preserve the original CoreSuite.TextTransforms cases and assertions with their owner.
public sealed partial class TypographySuite
{
    // #440, #653 and #677: preserve the dictionary's digraph and capitalization checks from GuiSuite.DictionaryLookup.
    [ Fact( DisplayName = "Serbian dictionary queries preserve capitalization and digraphs across scripts" ) ]
    public void PreservesSerbianCapitalization()
    {
        Assert.True( SerbianScript.OtherScript( "љубав" ) == "ljubav" );
        Assert.True( SerbianScript.OtherScript( "knjiga" ) == "књига" );
        Assert.True( SerbianScript.OtherScript( "БЕОГРАД" ) == "BEOGRAD" );
    }

    [ Fact( DisplayName = "Ligature proofing accepts untagged text without book metadata and preserves explicit language exceptions" ) ]
    public void CheckLigatureLanguageFallback()
    {
        var source = XhtmlSource( "<p>Oﬃce <span lang='fr'>ﬂeur</span> <span lang='bad_tag'>ﬁ</span></p>" );
        var preview = SourceTextTransform.PreviewProofingLigatures( source, 0, source.Length, null, ct: TestContext.Current.CancellationToken );
        Assert.True( preview.Changes.Count == 1 );
        Assert.True( preview.After == source.Replace( "Oﬃce", "Office", StringComparison.Ordinal ) );
    }

    [ Fact( DisplayName = "Sentence case follows Serbian digraphs across inline tags" ) ]
    public void CheckSentenceCase()
    {
        var source = XhtmlSource( "<p lang='sr-Latn'><em id='part'>ǆ</em>UNGLa. lJUBAV.</p>" );
        var start = source.IndexOf( "ǆ", StringComparison.Ordinal );
        var preview = SourceTextTransform.Preview( source, source.IndexOf( "</p>", StringComparison.Ordinal ), start, TextTransform.SentenceCase, ct: TestContext.Current.CancellationToken );
        var paragraph = XDocument.Parse( preview.After ).Descendants().Single( element => element.Name.LocalName == "p" );
        Assert.True( paragraph.Value == "ǅungla. Ljubav." && paragraph.Elements().Single().Attribute( "id" )?.Value == "part" );
    }

    [ Fact( DisplayName = "Canonical normalization preserves IDs links and code examples" ) ]
    public void CheckNormalization()
    {
        const string decomposed = "c\u030c";
        var source = XhtmlSource( $"<p id='{decomposed}'><a href='#{decomposed}'>{decomposed}</a> <code>{decomposed}</code></p>" );
        var composed = SourceTextTransform.Preview( source, 0, source.Length, TextTransform.Compose, ct: TestContext.Current.CancellationToken );
        Assert.True( composed.After.Contains( $"id='{decomposed}'", StringComparison.Ordinal ) );
        Assert.True( composed.After.Contains( $"href='#{decomposed}'>č</a>", StringComparison.Ordinal ) && composed.After.Contains( $"<code>{decomposed}</code>", StringComparison.Ordinal ) );
        var reversed = SourceTextTransform.Preview( composed.After, 0, composed.After.Length, TextTransform.Decompose, ct: TestContext.Current.CancellationToken );
        Assert.True( reversed.After == source );
    }

    [ Fact( DisplayName = "Unicode whitespace cleanup keeps nonbreaking space and CSS-defined preservation when requested" ) ]
    public async Task CheckWhitespace()
    {
        const string preserved = "<p style='white-space:pre-wrap'>keep   exactly</p>";
        var source = XhtmlSource( "<p>Join&#160;terms   on\nthis line</p>" + preserved + "<pre>Keep   code</pre>" );
        var book = await Html( "<p>Baseline</p>" );
        var path = book.AllDocuments.Single().Path;
        var keep = SourceTextTransform.PreviewWhitespace( source, 0, source.Length, book, path, false, ct: TestContext.Current.CancellationToken );
        Assert.True( keep.After.Contains( "Join&#160;terms on this line", StringComparison.Ordinal ) );
        Assert.True( keep.After.Contains( preserved, StringComparison.Ordinal ) && keep.After.Contains( "<pre>Keep   code</pre>", StringComparison.Ordinal ) );
        var include = SourceTextTransform.PreviewWhitespace( source, 0, source.Length, book, path, true, ct: TestContext.Current.CancellationToken );
        Assert.True( include.After.Contains( "Join terms on this line", StringComparison.Ordinal ) );
    }

    [ Fact( DisplayName = "Content language inventory records explicit inherited and unknown text ranges" ) ]
    public void CheckContentLanguages()
    {
        var source = XhtmlSource( "<p lang='sr-Latn'>Jedan <em>dva</em><span xml:lang='de'>Deutsch</span><i lang=''>Unknown</i></p><p>Plain</p>" );
        var uses = ContentLanguages.Read( "book.xhtml", source, ct: TestContext.Current.CancellationToken );
        Assert.True( uses.Select( use => source.Substring( use.Offset, use.Length ).Trim() ).SequenceEqual( [ "Jedan", "dva", "Deutsch", "Unknown", "Plain" ] ) );
        Assert.True( uses.Select( use => ( use.Language, use.DeclaredOnElement ) ).SequenceEqual( [ ( "sr-Latn", true ), ( "sr-Latn", false ), ( "de", true ), ( "", true ), ( null, false ) ] ) );
    }

    [ Fact( DisplayName = "Repeated text diagnostics report both adjacent ranges and protect code examples" ) ]
    public void CheckRepeatedText()
    {
        const string passage = "An adjacent duplicate passage";
        var source = XhtmlSource( $"<p>{passage}</p><p>An adjacent <em>duplicate</em> passage</p><p>Different text</p><p>{passage}</p><pre>{passage}\n{passage}</pre>" );
        var match = RepeatedText.Inspect( source, 0, source.Length, ct: TestContext.Current.CancellationToken ).Single();
        Assert.True( match.Preview == passage && source.Substring( match.First.Offset, match.First.Length ) == passage );
        Assert.True( source.Substring( match.Repeated.Offset, match.Repeated.Length ) == "An adjacent <em>duplicate</em> passage" );
    }

    [ Fact( DisplayName = "Mixed-script findings explain exact source ranges and leave foreign words and identifiers untouched" ) ]
    public void CheckMixedScripts()
    {
        var source = XhtmlSource( "<p lang='en'>pаssage <em>proper</em> <span lang='sr-Cyrl'>пример</span> id_pаssage <code>pаssage</code></p>" );
        var match = ScriptDiagnostics.Inspect( source, 0, source.Length, ct: TestContext.Current.CancellationToken ).Single();
        Assert.True( match is { Word: "pаssage", Suggestion: "passage", Scripts: "Latn / Cyrl" } );
        Assert.True( source.Substring( match.Range.Offset, match.Range.Length ) == match.Word );
    }

    [ Fact( DisplayName = "Confusable corrections apply only approved characters in the effective language" ) ]
    public void CheckConfusableSelection()
    {
        var source = XhtmlSource( "<p lang='en'>pаssage tеxt id_pаssage <span lang='el'>pаssage</span><code>pаssage</code></p>" );
        var preview = ScriptDiagnostics.PreviewConfusables( source, 0, source.Length, ct: TestContext.Current.CancellationToken );
        Assert.True( preview.Changes.Count == 2 );
        var approved = preview.SelectChanges( new HashSet<int> { preview.Changes[ 1 ].Start } );
        Assert.True( approved.After.Contains( "pаssage text id_pаssage <span lang='el'>pаssage</span><code>pаssage</code>", StringComparison.Ordinal ) );
    }

    [ Fact( DisplayName = "Serbian transliteration respects digraph cases lexical exceptions and declared foreign spans" ) ]
    public void CheckSerbianTransliteration()
    {
        var source = XhtmlSource( "<p lang='sr'>LJUBAV Njegoš nadživeti injekcija <em>čovek</em> <span lang='en'>Language</span></p>" );
        var cyrillic = SerbianTransliteration.Preview( source, 0, source.Length, true, false, ct: TestContext.Current.CancellationToken );
        Assert.True( cyrillic.After.Contains( "ЉУБАВ Његош надживети инјекција <em>човек</em> <span lang='en'>Language</span>", StringComparison.Ordinal ) );
        Assert.True( SerbianTransliteration.Preview( cyrillic.After, 0, cyrillic.After.Length, false, false, ct: TestContext.Current.CancellationToken ).After == source );
    }

    [ Fact( DisplayName = "OCR line-wrap review distinguishes likely joins, compounds and soft hyphens" ) ]
    public void CheckDehyphenation()
    {
        var source = XhtmlSource( "<p>exam-\nple and well-\nknown co\u00adpy</p><pre>exam-\nple</pre>" );
        var wrap = OcrHyphenation.Preview( source, 0, source.Length, false, ct: TestContext.Current.CancellationToken );
        Assert.True( wrap.Changes.Count == 1 && wrap.After.Contains( "<p>example and well-\nknown co\u00adpy</p><pre>exam-\nple</pre>", StringComparison.Ordinal ) );
        var soft = OcrHyphenation.Preview( source, 0, source.Length, true, ct: TestContext.Current.CancellationToken );
        Assert.True( soft.Changes.Count == 1 && soft.After == source.Replace( "co\u00adpy", "copy", StringComparison.Ordinal ) );
    }
}
