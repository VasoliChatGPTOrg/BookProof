using Avalonia.Layout;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string IgnoreWhitespaceCommand = "ignore-whitespace";
    private const string IgnoreSoftHyphensCommand = "ignore-soft-hyphens";
    private const string IncludeHiddenCommand = "include-hidden";
    private const string DiffGranularityCommand = "diff-granularity";
    private const string MenuIndicator = " ▾";
    private static readonly ImmutableArray<( string Command, TextScope Scope )> ComparisonScopeCommands = [
        ( "compare-main", TextScope.MainText ),
        ( "compare-notes", TextScope.Footnotes ),
        ( "compare-all", TextScope.All )
    ];
    private static readonly ImmutableArray<string> ComparisonToggleCommands = [ IgnoreWhitespaceCommand, IgnoreSoftHyphensCommand, IncludeHiddenCommand ];

    private Menu CompareOptionsMenu()
    {
        var root = _ribbon.ComparisonOptions;
        var scope = new MenuItem
        {
            Header = UiText.TextContent
        };
        foreach ( var ( id, value ) in ComparisonScopeCommands )
        {
            var item = new MenuItem
            {
                Header = ScopeChoiceLabel( value ),
                Tag = id,
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = value == TextScope.MainText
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
            ( UiText.SemanticText, "mode-compare" ), ( UiText.SourceDiff, "source-diff" ), ( UiText.ChangeTypes, "change-types" )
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
        foreach ( var id in ComparisonToggleCommands )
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
        _ => UiText.Options2
    };

    private static ( string Label, string Help ) ComparisonToggleText( string command ) => command switch
    {
        IgnoreWhitespaceCommand => ( UiText.IgnoreWhitespace, UiText.IgnoreWhitespaceHelp ),
        IgnoreSoftHyphensCommand => ( UiText.IgnoreSoftHyphens, UiText.IgnoreSoftHyphensHelp ),
        IncludeHiddenCommand => ( UiText.IncludeHiddenText, UiText.IncludeHiddenTextHelp ),
        _ => throw new ArgumentOutOfRangeException( nameof( command ) )
    };

    private static bool ComparisonToggleValue( CompareOptions options, string command ) => command switch
    {
        IgnoreWhitespaceCommand => options.IgnoreWhitespace,
        IgnoreSoftHyphensCommand => options.IgnoreSoftHyphens,
        IncludeHiddenCommand => options.IncludeHidden,
        _ => throw new ArgumentOutOfRangeException( nameof( command ) )
    };

    private IEnumerable<MenuItem> CommandMenuItems( string command ) => ( Commands.GetValueOrDefault( command ) ?? [] ).OfType<MenuItem>();

    private void UpdateCompareScopeControls()
    {
        var options = Session.Project.Options;
        var scope = options.Scope;
        foreach ( var ( id, value ) in ComparisonScopeCommands )
        {
            foreach ( var item in CommandMenuItems( id ) )
            {
                item.IsChecked = scope == value;
                item.IsEnabled = CommandUnavailable( id ) is null;
            }
        }

        foreach ( var id in ComparisonToggleCommands )
        {
            foreach ( var item in CommandMenuItems( id ) )
            {
                item.ToggleType = MenuItemToggleType.CheckBox;
                Explain( item, ComparisonToggleText( id ).Help );
                item.IsChecked = ComparisonToggleValue( options, id );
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

    private async Task SetComparisonContentAsync( TextScope scope )
    {
        if ( CommandRefused( ComparisonScopeCommands[ 0 ].Command ) )
            return;
        Session.ChangeComparisonOptions( Session.Project.Options with
        {
            Scope = scope
        } );
        await RefreshLiveAsync().ConfigureAwait(false);
        GlobalStatus.Text = UiText.Format( UiText.ComparisonContentCommittedSources, ContentScopeLabel( scope ) );
    }

    private void RegisterComparisonOptionCommands()
    {
        _commandRouter.Register( [ .. ComparisonToggleCommands ], ToggleComparisonOptionAsync, _ => ComparisonContentUnavailable() );
        foreach ( var ( id, scope ) in ComparisonScopeCommands )
        {
            _commandRouter.Register( id, () => SetComparisonContentAsync( scope ), ComparisonContentUnavailable );
        }

        _commandRouter.Register( DiffGranularityCommand, ToggleDiffGranularityAsync, ComparisonContentUnavailable );
    }

    /// <summary>Switches between word and grapheme differences; decisions on changes that read the same at both granularities stay reviewed.</summary>
    private async Task ToggleDiffGranularityAsync()
    {
        if ( CommandRefused( DiffGranularityCommand ) )
            return;
        var options = Session.Project.Options;
        var granularity = options.Granularity == DiffGranularity.Word ? DiffGranularity.Character : DiffGranularity.Word;
        Session.ChangeComparisonOptions( options with
        {
            Granularity = granularity
        } );
        await RefreshLiveAsync().ConfigureAwait(false);
        GlobalStatus.Text = UiText.Format( UiText.DiffGranularityChanged, granularity == DiffGranularity.Word ? UiText.DiffGranularityWords : UiText.DiffGranularityCharacters );
    }

    private async Task ToggleComparisonOptionAsync( string command )
    {
        if ( CommandRefused( command ) )
            return;
        var options = Session.Project.Options;
        var updated = command switch
        {
            IgnoreWhitespaceCommand => options with
            {
                IgnoreWhitespace = !options.IgnoreWhitespace
            },
            IgnoreSoftHyphensCommand => options with
            {
                IgnoreSoftHyphens = !options.IgnoreSoftHyphens
            },
            IncludeHiddenCommand => options with
            {
                IncludeHidden = !options.IncludeHidden
            },
            _ => throw new ArgumentOutOfRangeException( nameof( command ) )
        };
        Session.ChangeComparisonOptions( updated );
        await RefreshLiveAsync().ConfigureAwait(false);
        GlobalStatus.Text = UiText.ComparisonOptionsUpdatedCommittedSourcesDraftsRetained;
    }
}
