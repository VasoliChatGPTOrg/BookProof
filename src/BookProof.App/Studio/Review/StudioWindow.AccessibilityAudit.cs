namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task AuditAccessibilityAsync() => _sourceEdits.RunAsync( work => CommandRefused( "accessibility-audit" )
        ? Task.CompletedTask
        : ProblemNavigation.AuditAsync( () => work.IsCurrent, work.Token ) );

    private void ShowAccessibilityProblems()
    {
        var result = CurrentFindings( FindingSource.Accessibility );
        _problems.ShowAccessibility( result, result is not null && !Findings.IsCurrent( Session, result ) );
    }

    /// <summary>Opens a source range in Code and reports whether its unchanged target was still active for selection.</summary>
    private async Task<bool> RevealSourceRangeAsync( DocumentLocation location, int length, Func<bool>? current = null )
    {
        var snapshot = Selections.CaptureSource( Session.Open( location.Side, location.Path ) );
        await OpenExplorerLocationAsync( location, OwnsTarget );
        if ( !OwnsTarget() )
            return false;
        if ( !Selections.UsesCode )
        {
            await SetActiveEditorAsync( EditorView.Code );
        }

        if ( !OwnsTarget() || !Selections.UsesCode || !Views[ location.Side ].Editors.TryGetValue( location.Path, out var editor ) ||
             location.SourceOffset is not { } offset )
            return false;
        new SourceSelection( offset, Math.Min( offset + length, editor.Text.Length ) ).Restore( editor, true );
        return true;

        bool OwnsTarget() => Selections.OwnsSource( snapshot ) && snapshot.DraftUnchanged && current?.Invoke() != false;
    }
}
