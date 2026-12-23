using AngleSharp.Dom;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Navigation;

/// <summary>The book and notes panels share navigation with the Reading, References and View tabs.</summary>
public sealed class BookNavigationCommands( ReadingHistory history, HeadingNavigator headings, NoteNavigator navigator )
{
    public const string Back = "contents-back";
    public const string Forward = "contents-forward";
    private const string Next = "next-note";
    private const string Previous = "previous-note";
    private const string NextHeading = "read-next-heading";
    private const string PreviousHeading = "read-previous-heading";
    public const string Book = "book-contents";
    private const string Notes = "show-notes";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> History { get; } = [
        ( Back, "ContentsBack", "previous" ),
        ( Forward, "ContentsForward", "next" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Headings { get; } = [
        ( PreviousHeading, nameof( NavigationText.ReadPreviousHeading ), "chevron-left" ),
        ( NextHeading, nameof( NavigationText.ReadNextHeading ), "chevron-right" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> References { get; } = [
        ( Next, nameof( NavigationText.RibbonNextNote ), "next" ),
        ( Previous, nameof( NavigationText.RibbonPreviousNote ), "previous" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> BookPanel { get; } = [
        ( Book, nameof( NavigationText.ShowBookContents ), "tree" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> NotesPanel { get; } = [
        ( Notes, nameof( NavigationText.RibbonShowNotes ), "list" )
    ];

    public void RegisterLinks<T>( CommandRegistry<T> router, Func<IElement?> selected, Func<StudioRibbonTab, string?> unavailable,
        Func<string> missing ) where T : ICommandDeclaration
    {
        router.Register( "open-link-target", () => navigator.FollowAsync( selected(), false, missing ), () => unavailable( StudioRibbonTab.Link ) );
        router.Register( "footnote-go-reference", () => navigator.FollowAsync( selected(), true, missing ), () => unavailable( StudioRibbonTab.Footnote ) );
    }

    public void Register<T>( CommandRegistry<T> router, Func<Task> showBook, Func<Task> showNotes, Func<string?> notesUnavailable,
        Func<string?> bookUnavailable ) where T : ICommandDeclaration
    {
        router.Register( Book, showBook );
        router.Register( Notes, showNotes, notesUnavailable );
        router.Register( Back, () => history.StepAsync( true ), () => history.Unavailable( true ) );
        router.Register( Forward, () => history.StepAsync( false ), () => history.Unavailable( false ) );
        router.RegisterContentGroup( () =>
        {
            router.Register( NextHeading, () => headings.MoveAsync( true ), bookUnavailable );
            router.Register( PreviousHeading, () => headings.MoveAsync( false ), bookUnavailable );
            router.Register( Next, () => navigator.MoveAsync( true ), bookUnavailable );
            router.Register( Previous, () => navigator.MoveAsync( false ), bookUnavailable );
        } );
    }
}
