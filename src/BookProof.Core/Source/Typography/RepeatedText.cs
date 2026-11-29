using System.Text.RegularExpressions;

namespace BookProof.Core;

public sealed record RepeatedTextFinding( string Preview, SourceTextRange First, SourceTextRange Repeated );

/// <summary>Finds duplicate adjacent passages in author text. Findings carry source ranges and do not edit the book.</summary>
public static partial class RepeatedText
{
    private const int MinimumPassageLength = 20;

    public static ImmutableArray<RepeatedTextFinding> Inspect( string source, int anchor, int active, CancellationToken ct = default )
    {
        SourceStructure.CheckRange( source, anchor, active, ct );
        var ( start, end ) = SourceTextRuns.Bounds( source, anchor, active );
        var findings = ImmutableArray.CreateBuilder<RepeatedTextFinding>();
        ( string Text, SourceTextRange Range, string Language )? previous = null;
        foreach ( var group in TypographyText.Read( source, start, end, "", ct ) )
        {
            var offset = 0;
            foreach ( var line in group.Text.Split( '\n' ) )
            {
                ct.ThrowIfCancellationRequested();
                var text = Whitespace().Replace( line.Trim(), " " );
                if ( text.Length > 0 )
                {
                    var origins = group.Ranges( offset, line.Length );
                    var range = new SourceTextRange( origins[ 0 ].Offset, origins[ ^ 1 ].Offset + origins[ ^ 1 ].Length - origins[ 0 ].Offset );
                    if ( text.Length >= MinimumPassageLength && previous is { } candidate && candidate.Text == text && candidate.Language == group.Language )
                    {
                        findings.Add( new( text, candidate.Range, range ) );
                    }
                    previous = ( text, range, group.Language );
                }
                offset += line.Length + 1;
            }
        }
        return findings.ToImmutable();
    }

    [ GeneratedRegex( @"\s+", RegexOptions.CultureInvariant ) ]
    private static partial Regex Whitespace();
}
