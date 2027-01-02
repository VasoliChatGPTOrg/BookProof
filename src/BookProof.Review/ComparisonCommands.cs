using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Review;

/// <summary>Change one comparison setting on the committed books. Draft content stays in the source editors.</summary>
public sealed class ComparisonCommands( Func<ReviewSession?> current, Func<string, string> text )
{
    public const string Whitespace = "ignore-whitespace";
    public const string Hyphens = "ignore-soft-hyphens";
    public const string Hidden = "include-hidden";
    public const string Granularity = "diff-granularity";
    private const string Main = "compare-main";
    private const string Notes = "compare-notes";
    private const string All = "compare-all";

    public static ImmutableArray<( string Id, string TitleKey )> Normalization { get; } = [
        ( Whitespace, "ToggleIgnoringWhitespaceInComparison" ),
        ( Hyphens, "ToggleIgnoringSoftHyphensInComparison" ),
        ( Hidden, "ToggleIncludingHiddenTextInComparison" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Content { get; } = [
        ( Main, "CompareMainText", "paragraph" ),
        ( Notes, "CompareFootnotesAndEndnotes", "footnote" ),
        ( All, "CompareMainTextAndFootnotes", "book" )
    ];

    public static ImmutableArray<( string Id, string TitleKey )> Differences { get; } = [
        ( Granularity, "RibbonTextGranularity" )
    ];

    public static TextScope ScopeFor( string id ) => id switch
    {
        Main => TextScope.MainText,
        Notes => TextScope.Footnotes,
        All => TextScope.All,
        _ => throw new ArgumentOutOfRangeException( nameof( id ) )
    };

    public static bool IsChecked( CompareOptions options, string id ) => id switch
    {
        Whitespace => options.IgnoreWhitespace,
        Hyphens => options.IgnoreSoftHyphens,
        Hidden => options.IncludeHidden,
        Granularity => options.Granularity == DiffGranularity.Character,
        _ => options.Scope == ScopeFor( id )
    };

    public void Register<T>( CommandRegistry<T> router, Func<Task> refresh, Action<string, CompareOptions> applied,
        ReviewAnalysis? analysis = null, Action? restored = null )
        where T : ICommandDeclaration
    {
        router.RegisterGroup( () =>
        {
            router.Register( Whitespace, () => ChangeAsync( Whitespace ), Unavailable );
            router.Register( Hyphens, () => ChangeAsync( Hyphens ), Unavailable );
            router.Register( Hidden, () => ChangeAsync( Hidden ), Unavailable );
            router.Register( Granularity, () => ChangeAsync( Granularity ), Unavailable );
            router.Register( Main, () => ChangeAsync( Main ), Unavailable );
            router.Register( Notes, () => ChangeAsync( Notes ), Unavailable );
            router.Register( All, () => ChangeAsync( All ), Unavailable );
        } );
        return;

        string? Unavailable() => current()?.ComparisonSession is null ? text( "OpenAnOriginalAndRevisionToCompareContent" ) : null;

        async Task ChangeAsync( string id )
        {
            if ( current()?.ComparisonSession is not { } session )
                return;
            var options = session.Project.Options;
            var updated = id switch
            {
                Whitespace => options with
                {
                    IgnoreWhitespace = !options.IgnoreWhitespace
                },
                Hyphens => options with
                {
                    IgnoreSoftHyphens = !options.IgnoreSoftHyphens
                },
                Hidden => options with
                {
                    IncludeHidden = !options.IncludeHidden
                },
                Granularity => options with
                {
                    Granularity = options.Granularity == DiffGranularity.Word ? DiffGranularity.Character : DiffGranularity.Word
                },
                _ => options with
                {
                    Scope = ScopeFor( id )
                }
            };
            var original = session.Project.Before;
            var revision = session.Project.After;
            var previous = analysis?.CurrentComparison( session );
            var dirty = session.Dirty;
            session.ChangeComparisonOptions( updated );
            var version = session.ChangeVersion;
            await refresh();
            if ( !ReferenceEquals( current()?.ComparisonSession, session ) || session.Project.Options != updated ||
                !ReferenceEquals( original, session.Project.Before ) || !ReferenceEquals( revision, session.Project.After ) )
                return;
            if ( analysis is null || analysis.IsComparisonCurrent( session.Project ) )
            {
                applied( id, updated );
                return;
            }

            // #741. A stopped refresh leaves its last completed comparison in place. Restore its options
            // only while the same inputs and result still belong to this request.
            if ( previous is null || !ReferenceEquals( previous, analysis.Comparison ) ||
                version != session.ChangeVersion || !analysis.IsContentCurrent( session.Project ) )
                return;
            var restoreClean = !dirty && session.Dirty;
            session.ChangeComparisonOptions( options );
            if ( restoreClean )
            {
                // A synchronous edit from a change observer must not be marked saved by this rollback.
                session.MarkSaved( version + 1 );
            }
            restored?.Invoke();
        }
    }
}
