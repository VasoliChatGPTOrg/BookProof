namespace Vipl.BookProof.App.Dialogs.Transforms;

/// <summary>
/// The changed lines of one document a transformation would write, as plain text: each removed line with its number before and
/// each added line with its number after, so both places a change touches read together (#598, #601).
/// </summary>
internal static class ChangedLines
{
    /// <summary>The most changed lines shown for one document; the rest are counted.</summary>
    internal const int Limit = 400;

    internal static string Of( SourceFileTransformation file )
    {
        var changed = SourceComparison.CompareSource( file.Path, file.Before, file.After ).Lines.Where( line => line.Kind != SourceLineKind.Same ).ToArray();
        var shown = changed.Take( Limit ).Select( line => line.Kind == SourceLineKind.Removed
            ? UiText.Format( UiText.AutomationLineRemoved, line.BeforeLine, line.Text )
            : UiText.Format( UiText.AutomationLineAdded, line.AfterLine, line.Text ) );
        return string.Join( "\n", changed.Length > Limit ? shown.Append( UiText.Format( UiText.AutomationLinesNotShown, changed.Length - Limit ) ) : shown );
    }
}
