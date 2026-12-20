using Vipl.BookProof.Typography.Localization;

namespace Vipl.BookProof.Typography;

/// <summary>Owns sequential correction passes and their source maps for one immutable preview request.</summary>
internal sealed class TypographyPreviewBuilder( string source, int start, int end, TypographyOptions options, CancellationToken ct )
{
    private const int MaximumChanges = 10_000;
    private const int ContextLead = 20;
    private const int ContextLength = 60;

    private readonly string _source = source;
    private string _current = source;
    private int _start = start, _end = end;
    private readonly List<TypographyChange> _changes = [];
    private readonly List<SourceCleanupPreview> _passes = [];

    internal TypographyPreview Build()
    {
        if ( options.NormalizeDiacritics )
        {
            Apply( TypographyRule.Diacritics, group => TypographyRules.Diacritics( group.Text ) );
        }
        foreach ( var rule in options.Substitutions )
        {
            Apply( TypographyRule.Substitution, group => TypographyRules.Substitute( group.Text, rule ) );
        }
        if ( options.SmartQuotes )
        {
            Apply( TypographyRule.SmartQuotes, group => TypographyRules.SmartQuotes( group.Text, group.Language, options.Quotes ) );
        }
        if ( options.BindWords )
        {
            Apply( TypographyRule.NonbreakingSpace, group => TypographyRules.NonbreakingWords( group.Text, options.NonbreakingWords ) );
        }
        if ( options.RemoveSoftHyphens )
        {
            Apply( TypographyRule.SoftHyphen, group => TypographyRules.SoftHyphens( group.Text ) );
        }
        return new( _source, _current, options, _changes, _passes );
    }

    private void Apply( TypographyRule kind, Func<TypographyText, IEnumerable<TypographyReplacement>> replace )
    {
        var edits = new List<SourceCleanupChange>();
        foreach ( var group in TypographyText.Read( _current, _start, _end, options.Language, ct ) )
        {
            foreach ( var replacement in replace( group ) )
            {
                ct.ThrowIfCancellationRequested();
                Add( kind, group, replacement, edits );
            }
        }
        if ( edits.Count == 0 )
            return;
        var pass = SourceCleanupPreview.Apply( _current, edits, ct );
        _start = pass.MapOffset( _start );
        _end = pass.MapOffset( _end );
        _current = pass.After;
        _passes.Add( pass );
    }

    private void Add( TypographyRule kind, TypographyText group, TypographyReplacement replacement, List<SourceCleanupChange> edits )
    {
        if ( _changes.Count == MaximumChanges )
        {
            throw new InvalidDataException( TypographyErrors.TypographyChangeLimit );
        }
        var before = group.Text.Substring( replacement.Start, replacement.Length );
        var contextStart = Math.Max( 0, replacement.Start - ContextLead );
        _changes.Add( new( kind, group.Language, before, replacement.Text,
            group.Text.Substring( contextStart, Math.Min( ContextLength, group.Text.Length - contextStart ) ) ) );
        var first = true;
        foreach ( var range in group.Ranges( replacement.Start, replacement.Length ) )
        {
            var after = first ? XmlSyntax.EscapeText( replacement.Text ) : "";
            edits.Add( new( range.Offset, range.Length, _current.Substring( range.Offset, range.Length ), after, TypographyErrors.ApplyTypographyCorrection ) );
            first = false;
        }
    }
}
