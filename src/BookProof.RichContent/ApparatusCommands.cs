using System.Collections.Immutable;
using Vipl.BookProof.Modules;
using ApparatusEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.RichContent;

public sealed record ApparatusActions( Func<Task> Footnote, Func<Task> Endnote, Func<Task> Remove, Func<Task> Renumber, Func<Task> IndexEntry, Func<Task> Index );

/// <summary>
/// Notes and index entries are written at an editable content position. Removal also needs the caret inside a footnote.
/// Renumbering works on the whole revision, so it needs no content position.
/// </summary>
public sealed class ApparatusCommands( Func<string?> revisionUnavailable, Func<string?> editingUnavailable, Func<string?> footnoteUnavailable )
{
    public const string Footnote = "insert-footnote";
    public const string Endnote = "insert-endnote";
    public const string Remove = "footnote-remove";
    private const string Renumber = "footnote-renumber";
    public const string IndexEntry = "insert-index-entry";
    public const string Index = "insert-index";

    public static ImmutableArray<ApparatusEntry> Indexes { get; } = [
        ( Index, "RibbonInsertIndex", "book" )
    ];

    public static ImmutableArray<ApparatusEntry> Footnotes { get; } = [
        ( Footnote, "InsertOrEditFootnote", "footnote" )
    ];

    public static ImmutableArray<ApparatusEntry> Removal { get; } = [
        ( Remove, "RibbonRemoveFootnote", "trash" )
    ];

    public static ImmutableArray<ApparatusEntry> Numbering { get; } = [
        ( Renumber, "RibbonRenumberFootnotes", "ordered-list" )
    ];

    public static ImmutableArray<ApparatusEntry> Endnotes { get; } = [
        ( Endnote, "RibbonEndnote", "footnote" )
    ];

    public static ImmutableArray<ApparatusEntry> Entries { get; } = [
        ( IndexEntry, "RibbonIndexEntry", "bookmark" )
    ];

    public void Register<T>( CommandRegistry<T> router, ApparatusActions actions ) where T : ICommandDeclaration
    {
        router.Register( Renumber, actions.Renumber, revisionUnavailable );
        router.Register( Footnote, actions.Footnote, editingUnavailable );
        router.Register( Endnote, actions.Endnote, editingUnavailable );
        router.Register( IndexEntry, actions.IndexEntry, editingUnavailable );
        router.Register( Index, actions.Index, editingUnavailable );
        router.Register( Remove, actions.Remove, () => footnoteUnavailable() ?? editingUnavailable() );
    }
}
