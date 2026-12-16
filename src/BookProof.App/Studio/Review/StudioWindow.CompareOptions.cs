namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ComparisonOptionsMenu ComparisonMenu => field ??= new( _ribbon.ComparisonOptions, Commands, Track, CommandUnavailable );

    private Menu CompareOptionsMenu() => ComparisonMenu.Build( Session.Project.Options );

    private void UpdateCompareScopeControls() => ComparisonMenu.Refresh( Session.Project.Options );

    private void RegisterComparisonOptionCommands()
    {
        ComparisonCommands commands = new( () => Decisions, UiText.Lookup );
        commands.Register( _commandRouter, RefreshAfterStructureChangeAsync, ( id, options ) => GlobalStatus.Text = ComparisonOptionsMenu.Applied( id, options ) );
    }
}
