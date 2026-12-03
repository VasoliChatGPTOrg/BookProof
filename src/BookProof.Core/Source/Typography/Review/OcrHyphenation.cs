using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>Proposes OCR line joins separately from discretionary soft-hyphen removal.</summary>
public static partial class OcrHyphenation
{
    private static readonly HashSet<string> CompoundPrefixes = new( StringComparer.OrdinalIgnoreCase )
    {
        "ex", "half", "non", "self", "vice", "well"
    };

    public static SourceCleanupPreview Preview( string source, int anchor, int active, bool softHyphens, CancellationToken ct = default )
    {
        var changes = new List<SourceCleanupChange>();
        foreach ( var group in TypographyText.ReadSelection( source, anchor, active, ct ) )
        {
            if ( softHyphens )
            {
                foreach ( var replacement in TypographyRules.SoftHyphens( group.Text ) )
                {
                    ct.ThrowIfCancellationRequested();
                    SourceTextTransform.Replace( source, group.Ranges( replacement.Start, replacement.Length ), "", ErrorText.RemoveDiscretionaryHyphen, changes );
                }
                continue;
            }
            foreach ( Match match in LineWrap().Matches( group.Text ) )
            {
                ct.ThrowIfCancellationRequested();
                if ( CompoundPrefixes.Contains( match.Groups[ "prefix" ].Value ) )
                    continue;
                var cut = match.Groups[ "cut" ];
                var ranges = group.Ranges( cut.Index, cut.Length );
                if ( ranges.Length == 1 )
                {
                    SourceTextTransform.Replace( source, ranges, "", ErrorText.JoinOcrLineWrap, changes );
                }
            }
        }
        return SourceCleanupPreview.Apply( source, changes, ct );
    }

    [ GeneratedRegex( @"(?<![\p{L}\p{N}_])(?<prefix>\p{L}{2,})(?<cut>[-\u2010][ \t]*\r?\n[ \t]*)(?=\p{Ll}{2,}(?![\p{L}\p{N}_]))", RegexOptions.CultureInvariant ) ]
    private static partial Regex LineWrap();
}
