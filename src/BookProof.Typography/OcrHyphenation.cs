using System.Text.RegularExpressions;
using Vipl.BookProof.Typography.Localization;

namespace Vipl.BookProof.Typography;

/// <summary>
/// A word that a line-end hyphen split in one author text: the letters before the hyphen, the lowercase word after the line
/// end, and the cut between them (the hyphen with the line end and the spaces around it) as text positions.
/// </summary>
public sealed record OcrLineWrap( string Prefix, string Suffix, int Start, int Length, bool CompoundPrefix );

/// <summary>Proposes OCR line joins separately from discretionary soft-hyphen removal.</summary>
public static partial class OcrHyphenation
{
    private static readonly HashSet<string> CompoundPrefixes = [ with( StringComparer.OrdinalIgnoreCase ), "ex", "half", "non", "self", "vice", "well" ];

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
                    SourceTextTransform.Replace( source, group.Ranges( replacement.Start, replacement.Length ), "", TypographyErrors.RemoveDiscretionaryHyphen, changes );
                }
                continue;
            }
            foreach ( var wrap in LineWraps( group.Text ) )
            {
                ct.ThrowIfCancellationRequested();
                if ( wrap.CompoundPrefix )
                    continue;
                var ranges = group.Ranges( wrap.Start, wrap.Length );
                if ( ranges.Length == 1 )
                {
                    SourceTextTransform.Replace( source, ranges, "", TypographyErrors.JoinOcrLineWrap, changes );
                }
            }
        }
        return SourceCleanupPreview.Apply( source, changes, ct );
    }

    /// <summary>
    /// The words a line-end hyphen split in one author text: two or more letters, a hyphen, a line end, then a lowercase word.
    /// A prefix that usually keeps its hyphen in a compound is marked, not left out.
    /// </summary>
    public static IEnumerable<OcrLineWrap> LineWraps( string text )
    {
        foreach ( Match match in LineWrap().Matches( text ) )
        {
            var prefix = match.Groups[ "prefix" ].Value;
            var cut = match.Groups[ "cut" ];
            yield return new( prefix, match.Groups[ "suffix" ].Value, cut.Index, cut.Length, CompoundPrefixes.Contains( prefix ) );
        }
    }

    [ GeneratedRegex( @"(?<![\p{L}\p{N}_])(?<prefix>\p{L}{2,})(?<cut>[-\u2010][ \t]*\r?\n[ \t]*)(?=(?<suffix>\p{Ll}{2,})(?![\p{L}\p{N}_]))", RegexOptions.CultureInvariant ) ]
    private static partial Regex LineWrap();
}
