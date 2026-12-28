using Avalonia.Layout;

namespace Vipl.BookProof.Review;

/// <summary>Builds the comparison menu and reflects the current committed comparison in its labels and toggles.</summary>
public sealed class ComparisonOptionsMenu( MenuItem root, IReadOnlyDictionary<string, List<Control>> controls, Action<string, Control> track, Func<string, string?> unavailable )
{
    private const string MenuIndicator = " ▾";

    private static ImmutableArray<( string Id, string TitleKey )> Toggles { get; } = [ .. ComparisonCommands.Normalization, .. ComparisonCommands.Differences ];

    public Menu Build( CompareOptions options )
    {
        var scope = new MenuItem
        {
            Header = ReviewText.TextContent
        };
        foreach ( var ( id, _, _ ) in ComparisonCommands.Content )
        {
            var item = new MenuItem
            {
                Header = ScopeChoiceLabel( ComparisonCommands.ScopeFor( id ) ),
                Tag = id,
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = ComparisonCommands.IsChecked( options, id )
            };
            scope.Items.Add( item );
            track( id, item );
        }
        root.Items.Add( scope );
        var grouping = new MenuItem
        {
            Header = ReviewText.GroupChangesByFile,
            ToggleType = MenuItemToggleType.CheckBox
        };
        track( "group-changes-file", grouping );
        root.Items.Add( grouping );
        foreach ( var ( label, id ) in new[]
        {
            ( ReviewText.SemanticText, "mode-compare" ), ( ReviewText.SourceDiff, "source-diff" ), ( ReviewText.ChangeTypes, "change-types" )
        } )
        {
            var item = new MenuItem
            {
                Header = label,
                Tag = id
            };
            root.Items.Add( item );
            track( id, item );
        }
        root.Items.Add( new Separator() );
        foreach ( var ( id, _ ) in Toggles )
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
            track( id, item );
        }
        return new Menu
        {
            Items = { root },
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static string ScopeChoiceLabel( TextScope scope ) => scope == TextScope.Footnotes ? ReviewText.FootnotesAndEndnotes : ChangeTypeText.Scope( scope );

    private static string ScopeOptionsCaption( TextScope scope ) => scope switch
    {
        TextScope.Footnotes => ReviewText.OptionsNotes,
        TextScope.All => ReviewText.OptionsAllText,
        _ => ControlsText.Options2
    };

    private static ( string Label, string Help ) ComparisonToggleText( string command ) => command switch
    {
        ComparisonCommands.Whitespace => ( ReviewText.IgnoreWhitespace, ReviewText.IgnoreWhitespaceHelp ),
        ComparisonCommands.Hyphens => ( ReviewText.IgnoreSoftHyphens, ReviewText.IgnoreSoftHyphensHelp ),
        ComparisonCommands.Granularity => ( ControlsText.Format( ControlsText.TwoPartDetail, ReviewText.RibbonTextGranularity, ReviewText.DiffGranularityCharacters ), ReviewText.RibbonTextGranularity ),
        ComparisonCommands.Hidden => ( ReviewText.IncludeHiddenText, ReviewText.IncludeHiddenTextHelp ),
        _ => throw new ArgumentOutOfRangeException( nameof( command ) )
    };

    private IEnumerable<MenuItem> CommandMenuItems( string command ) => ( controls.GetValueOrDefault( command ) ?? [] ).OfType<MenuItem>();

    public void Refresh( CompareOptions options )
    {
        var scope = options.Scope;
        foreach ( var ( id, _, _ ) in ComparisonCommands.Content )
        {
            foreach ( var item in CommandMenuItems( id ) )
            {
                item.IsChecked = ComparisonCommands.IsChecked( options, id );
                item.IsEnabled = unavailable( id ) is null;
            }
        }

        foreach ( var ( id, _ ) in Toggles )
        {
            foreach ( var item in CommandMenuItems( id ) )
            {
                item.ToggleType = MenuItemToggleType.CheckBox;
                Explain( item, ComparisonToggleText( id ).Help );
                item.IsChecked = ComparisonCommands.IsChecked( options, id );
                item.IsEnabled = unavailable( id ) is null;
            }
        }

        foreach ( var item in CommandMenuItems( "change-types" ) )
        {
            item.IsEnabled = unavailable( "change-types" ) is null;
        }

        var custom = !options.IgnoreWhitespace || !options.IgnoreSoftHyphens || options.IncludeHidden || options.Granularity != DiffGranularity.Word;
        root.Header = ScopeOptionsCaption( scope ) + ( custom ? ReviewText.CustomOptionsSuffix : "" ) + MenuIndicator;
        var summary = ControlsText.Format( ReviewText.ComparisonOptionsSummary,
            ChangeTypeText.Scope( scope ),
            options.IgnoreWhitespace ? ControlsText.On : ControlsText.Off,
            options.IgnoreSoftHyphens ? ControlsText.On : ControlsText.Off,
            options.IncludeHidden ? ReviewText.Included : ReviewText.Excluded );
        Describe( root, ReviewText.ComparisonOptions, summary );
    }

    public static string Applied( string id, CompareOptions options ) => id switch
    {
        ComparisonCommands.Granularity => ControlsText.Format( ReviewText.DiffGranularityChanged,
            options.Granularity == DiffGranularity.Word ? ReviewText.DiffGranularityWords : ReviewText.DiffGranularityCharacters ),
        ComparisonCommands.Whitespace or ComparisonCommands.Hyphens or ComparisonCommands.Hidden =>
            ReviewText.ComparisonOptionsUpdatedCommittedSourcesDraftsRetained,
        _ => ControlsText.Format( ReviewText.ComparisonContentCommittedSources, ChangeTypeText.Scope( options.Scope ) )
    };
}
