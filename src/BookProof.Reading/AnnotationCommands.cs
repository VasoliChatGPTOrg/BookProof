namespace Vipl.BookProof.Reading;

/// <summary>The palette keeps the ink tools between creating a mark and working with an existing one.</summary>
public sealed class AnnotationCommands( Func<AnnotationSession?> current, Func<ReadingAnnotation?> selected, Func<BlockInk?> selectedInk, Func<bool> hasSource,
    Func<string, string> text )
{
    private readonly ReadingAvailability<AnnotationSession> _availability = new( current, text );

    public const string Highlight = "annotate-highlight";
    private const string Underline = "annotate-underline";
    public const string Note = "annotate-note";
    public const string Edit = "annotation-edit";
    public const string Remove = "annotation-remove";
    public const string Go = "annotation-go";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Creation { get; } = [
        ( Highlight, "RibbonHighlightText", "text-color" ),
        ( Underline, "RibbonUnderlineText", "underline" ),
        ( Note, "RibbonAnnotationNote", "plus" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Selection { get; } = [
        ( Edit, "RibbonEditAnnotation", "edit" ),
        ( Remove, "RibbonRemoveAnnotation", "trash" ),
        ( Go, "RibbonGoToAnnotation", "next" )
    ];

    public ImmutableArray<string> Register<T>( CommandRegistry<T> router, Func<AnnotationKind, Task> create,
        Func<Task> edit, Func<Task> remove, Func<Task> go ) where T : ICommandDeclaration => router.RegisterGroup( () =>
    {
        router.Register( Highlight, () => create( AnnotationKind.Highlight ), SourceUnavailable );
        router.Register( Underline, () => create( AnnotationKind.Underline ), SourceUnavailable );
        router.Register( Note, () => create( AnnotationKind.Note ), SourceUnavailable );
        router.Register( Edit, edit, SelectionUnavailable );
        router.Register( Remove, remove, MarkUnavailable );
        router.Register( Go, go, MarkUnavailable );
    } );

    private string? SourceUnavailable() => _availability.Require( _ => hasSource(), "SelectTextToAnnotate" );

    private string? SelectionUnavailable() => _availability.Require( HasAnnotation, "SelectAnAnnotation" );

    /// <summary>The ink of a block stands in the same list and is opened and removed there as well. It has no note to edit.</summary>
    private string? MarkUnavailable() => _availability.Require( view => HasAnnotation( view ) || selectedInk() is { } ink && view.Owns( ink ), "SelectAnAnnotation" );

    private bool HasAnnotation( AnnotationSession view ) => selected() is { } mark && view.Owns( mark );
}
