namespace Vipl.BookProof.Core;

public enum OcrArtifact
{
    LineWrap, MixedScript, Repetition
}

public sealed record OcrFinding( SourceTextRange Range, string Evidence, OcrArtifact Artifact, SourceCleanupChange? Suggestion = null );

public static class OcrFindings
{
    public static ImmutableArray<OcrFinding> Read( string source, int anchor, int active, CancellationToken ct = default )
    {
        var joins = OcrHyphenation.Preview( source, anchor, active, false, ct ).Changes
            .Select( change => new OcrFinding( new( change.Start, change.Length ), Excerpt( source, change.Start, change.Length ), OcrArtifact.LineWrap, change ) );
        var mixed = ScriptDiagnostics.Inspect( source, anchor, active, ct )
            .Where( finding => finding.Suggestion is not null )
            .Select( finding => new OcrFinding( finding.Range, finding.Word, OcrArtifact.MixedScript ) );
        var repeated = RepeatedText.Inspect( source, anchor, active, ct )
            .Select( finding => new OcrFinding( finding.Repeated, finding.Preview, OcrArtifact.Repetition ) );
        return [ .. joins.Concat( mixed ).Concat( repeated ).OrderBy( finding => finding.Range.Offset ) ];
    }

    private static string Excerpt( string source, int offset, int length )
    {
        const int ContextCharacters = 12;
        var first = Math.Max( offset - ContextCharacters, 0 );
        var last = Math.Min( offset + length + ContextCharacters, source.Length );
        return source[ first .. last ].Replace( "\r", "", StringComparison.Ordinal ).Replace( '\n', '↵' );
    }
}
