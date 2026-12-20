namespace Vipl.BookProof.Formatting;

/// <summary>Owns the scope and approval of a style optimization across both dialogs.</summary>
public sealed class StyleOptimizationWorkflow( IStyleLibraryHost host,
    Func<bool, bool, Task<StyleOptimizationSettings?>> options,
    Func<StyleOptimizationPreview, Task<StyleOptimizationChoice?>> approve,
    Func<IDisposable> preparing,
    Action captureReading )
{
    private readonly BookStyleTargets _targets = new( host );

    public Task RunAsync( CharacterTarget? selection, Func<bool> selectionCurrent ) => host.RunAsync( async work =>
    {
        var context = _targets.Capture();
        var path = host.ActiveRevisionPath is { } active && context.Book.FindDocument( active ) is not null ? active : null;
        var selected = path is not null && selection?.Path == path && selection.Anchor != selection.Active;
        var settings = await options( path is not null, selected );
        if ( settings is null || !work.IsCurrent || !_targets.IsCurrent( context ) )
            return;

        if ( !CanContinue() )
            return;
        StyleOptimizationPreview preview;
        using ( preparing() )
        {
            var request = new StyleOptimizationRequest( settings.Scope, settings.Mode, path, selected ? selection : null );
            preview = await context.Session.PreviewStyleOptimizationAsync( request, work.Token );
        }
        if ( !CanContinue() )
            return;
        var choice = await approve( preview );
        if ( choice is null || !CanContinue() )
            return;
        captureReading();
        var files = await context.Session.ApplyStyleOptimizationAsync( preview, choice.SuggestionId, choice.Name, work.Token );
        if ( work.IsCurrent )
        {
            await _targets.CompleteAsync( context, ControlsText.Format( FormattingText.OptimizationApplied, files.Length ), structureChanged: false );
        }
        return;

        bool CanContinue()
        {
            if ( !work.IsCurrent )
                return false;
            if ( _targets.IsCurrent( context )
                && ( settings.Scope == StyleOptimizationScope.EntireEpub || path is not null && path == host.ActiveRevisionPath )
                && ( settings.Scope != StyleOptimizationScope.Selection || selected && selectionCurrent() ) )
                return true;
            host.Report( FormattingText.BookStyleTargetChanged );
            return false;
        }
    } );
}
