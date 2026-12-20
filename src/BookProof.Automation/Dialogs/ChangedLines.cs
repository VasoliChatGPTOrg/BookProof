using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Automation;

/// <summary>
/// The changed lines of one document a transformation would write, as plain text: each removed line with its number before and
/// each added line with its number after, so both places a change touches read together (#598, #601).
/// </summary>
public static class ChangedLines
{
    /// <summary>The most changed lines shown for one document; the rest are counted.</summary>
    private const int Limit = 400;

    public static string Of( SourceFileTransformation file )
    {
        var changed = SourceComparison.CompareSource( file.Path, file.Before, file.After ).Lines.Where( line => line.Kind != SourceLineKind.Same ).ToArray();
        var shown = changed.Take( Limit ).Select( line => line.Kind == SourceLineKind.Removed
            ? ControlsText.Format( AutomationText.AutomationLineRemoved, line.BeforeLine, line.Text )
            : ControlsText.Format( AutomationText.AutomationLineAdded, line.AfterLine, line.Text ) );
        return string.Join( "\n", changed.Length > Limit ? shown.Append( ControlsText.Format( AutomationText.AutomationLinesNotShown, changed.Length - Limit ) ) : shown );
    }
}
