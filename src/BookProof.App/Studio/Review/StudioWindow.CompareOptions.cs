namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ComparisonOptionsMenu ComparisonMenu => field ??= new( _ribbon.ComparisonOptions, Commands, Track, CommandUnavailable );

    private Menu CompareOptionsMenu() => ComparisonMenu.Build( Session.Project.Options );

    private void UpdateCompareScopeControls() => ComparisonMenu.Refresh( Session.Project.Options );
}
