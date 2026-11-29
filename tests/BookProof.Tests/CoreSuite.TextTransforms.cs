internal sealed partial class CoreSuite
{
    private Task TextTransforms() => Test( "Sentence case follows Serbian digraphs across inline tags", CheckSentenceCase );

    private Task CheckSentenceCase()
    {
        var source = XhtmlSource( "<p lang='sr-Latn'><em id='part'>ǆ</em>UNGLa. lJUBAV.</p>" );
        var start = source.IndexOf( "ǆ", StringComparison.Ordinal );
        var preview = SourceTextTransform.Preview( source, source.IndexOf( "</p>", StringComparison.Ordinal ), start, TextTransform.SentenceCase );
        var paragraph = XDocument.Parse( preview.After ).Descendants().Single( element => element.Name.LocalName == "p" );
        Check( paragraph.Value == "ǅungla. Ljubav." && paragraph.Elements().Single().Attribute( "id" )?.Value == "part" );
        return Task.CompletedTask;
    }
}
