internal sealed partial class CoreSuite
{
    private async Task TextTransforms()
    {
        await Test( "Sentence case follows Serbian digraphs across inline tags", CheckSentenceCase );
        await Test( "Canonical normalization preserves IDs links and code examples", CheckNormalization );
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
}
