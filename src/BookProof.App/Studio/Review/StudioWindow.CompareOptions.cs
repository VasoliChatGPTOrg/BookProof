using Avalonia.Layout;
using Vipl.BookProof.Review;
using Vipl.BookProof.Review.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string MenuIndicator = " ▾";

    private Menu CompareOptionsMenu()
    {
        var root = _ribbon.ComparisonOptions;
        var scope = new MenuItem
        {
            Header = UiText.TextContent
        };
        foreach ( var ( id, _, _ ) in ComparisonCommands.Content )
        {
            var item = new MenuItem
            {
                Header = ScopeChoiceLabel( ComparisonCommands.ScopeFor( id ) ),
                Tag = id,
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = ComparisonCommands.IsChecked( Session.Project.Options, id )
            };
            scope.Items.Add( item );
            Track( id, item );
        }
        root.Items.Add( scope );
        var grouping = new MenuItem
        {
            Header = UiText.GroupChangesByFile,
            ToggleType = MenuItemToggleType.CheckBox
        };
        Track( "group-changes-file", grouping );
        root.Items.Add( grouping );
        foreach ( var ( label, id ) in new[]
        {
            ( UiText.SemanticText, "mode-compare" ), ( UiText.SourceDiff, "source-diff" ), ( ReviewText.ChangeTypes, "change-types" )
        } )
        {
            var item = new MenuItem
            {
                Header = label,
                Tag = id
            };
            root.Items.Add( item );
            Track( id, item );
        }
        root.Items.Add( new Separator() );
        foreach ( var ( id, _ ) in ComparisonCommands.Normalization )
        {
            var ( label, help ) = ComparisonToggleText( id );
            var item = new MenuItem
            {
                Header = label,
                Tag = id,
                ToggleType = MenuItemToggleType.CheckBox
            };
            Explain( item, help );
            root.Items.Add( item );
            Track( id, item );
        }
        return new Menu
        {
            Items = { root },
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static string ContentScopeLabel( TextScope scope ) => ChangeTypeText.Scope( scope );

    private static string ScopeChoiceLabel( TextScope scope ) => scope == TextScope.Footnotes ? UiText.FootnotesAndEndnotes : ContentScopeLabel( scope );

    private static string ScopeOptionsCaption( TextScope scope ) => scope switch
    {
        TextScope.Footnotes => UiText.OptionsNotes,
        TextScope.All => UiText.OptionsAllText,
        _ => ControlsText.Options2
    };

    private static ( string Label, string Help ) ComparisonToggleText( string command ) => command switch
    {
        ComparisonCommands.Whitespace => ( UiText.IgnoreWhitespace, UiText.IgnoreWhitespaceHelp ),
        ComparisonCommands.Hyphens => ( UiText.IgnoreSoftHyphens, UiText.IgnoreSoftHyphensHelp ),
        ComparisonCommands.Hidden => ( UiText.IncludeHiddenText, UiText.IncludeHiddenTextHelp ),
        _ => throw new ArgumentOutOfRangeException( nameof( command ) )
    };

    private IEnumerable<MenuItem> CommandMenuItems( string command ) => ( Commands.GetValueOrDefault( command ) ?? [] ).OfType<MenuItem>();

    private void UpdateCompareScopeControls()
    {
        var options = Session.Project.Options;
        var scope = options.Scope;
        foreach ( var ( id, _, _ ) in ComparisonCommands.Content )
        {
            foreach ( var item in CommandMenuItems( id ) )
            {
                item.IsChecked = ComparisonCommands.IsChecked( options, id );
                item.IsEnabled = CommandUnavailable( id ) is null;
            }
        }

        foreach ( var ( id, _ ) in ComparisonCommands.Normalization )
        {
            foreach ( var item in CommandMenuItems( id ) )
            {
                item.ToggleType = MenuItemToggleType.CheckBox;
                Explain( item, ComparisonToggleText( id ).Help );
                item.IsChecked = ComparisonCommands.IsChecked( options, id );
                item.IsEnabled = CommandUnavailable( id ) is null;
            }
        }

        foreach ( var item in CommandMenuItems( "change-types" ) )
        {
            item.IsEnabled = CommandUnavailable( "change-types" ) is null;
        }

        var parent = _ribbon.ComparisonOptions;
        var custom = !options.IgnoreWhitespace || !options.IgnoreSoftHyphens || options.IncludeHidden || options.Granularity != DiffGranularity.Word;
        parent.Header = ScopeOptionsCaption( scope ) + ( custom ? UiText.CustomOptionsSuffix : "" ) + MenuIndicator;
        var summary = UiText.Format( UiText.ComparisonOptionsSummary,
            ContentScopeLabel( scope ),
            options.IgnoreWhitespace ? UiText.On : UiText.Off,
            options.IgnoreSoftHyphens ? UiText.On : UiText.Off,
            options.IncludeHidden ? UiText.Included : UiText.Excluded );
        Describe( parent, UiText.ComparisonOptions, summary );
    }

    private void RegisterComparisonOptionCommands()
    {
        ComparisonCommands commands = new( () => Decisions, UiText.Lookup );
        commands.Register( _commandRouter, RefreshAfterStructureChangeAsync, ShowComparisonOption );
    }

    private void ShowComparisonOption( string id, CompareOptions options ) => GlobalStatus.Text = id switch
    {
        ComparisonCommands.Granularity => UiText.Format( UiText.DiffGranularityChanged,
            options.Granularity == DiffGranularity.Word ? UiText.DiffGranularityWords : UiText.DiffGranularityCharacters ),
        ComparisonCommands.Whitespace or ComparisonCommands.Hyphens or ComparisonCommands.Hidden =>
            UiText.ComparisonOptionsUpdatedCommittedSourcesDraftsRetained,
        _ => UiText.Format( UiText.ComparisonContentCommittedSources, ContentScopeLabel( options.Scope ) )
    };
}
