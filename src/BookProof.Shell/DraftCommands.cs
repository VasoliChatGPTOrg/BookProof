using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using DraftEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.Shell;

public sealed record DraftActions( Func<Task> Open, Func<Task> ApplySelected, Func<Task> ApplyAll, Func<Task> Refresh, Func<bool, Task> History );

/// <summary>All drafts share file write ownership. Discard and draft history can only target a writable, active book surface.</summary>
public sealed class DraftCommands( Func<ShellSession?> current, FileWriteState writes, Func<ValidationCheck> validation,
    FileCommandRules rules, Func<bool> pdfFocused, Func<string?> selectionUnavailable, Func<string, string> text )
{
    public const string Apply = "apply-drafts";
    public const string Selected = "apply-selected-drafts";
    public const string Pending = "drafts";
    private const string Discard = "discard-draft";
    private const string Undo = "undo";
    private const string Redo = "redo";

    public static ImmutableArray<DraftEntry> Selection { get; } = [
        ( Selected, "RibbonApplySelectedDrafts", "accept" )
    ];

    public static ImmutableArray<DraftEntry> History { get; } = [
        ( Undo, "UndoActiveDraftOrCommittedTransaction", "undo" ),
        ( Redo, "RedoActiveDraftOrCommittedTransaction", "redo" )
    ];

    public static ImmutableArray<DraftEntry> List { get; } = [
        ( Pending, "PendingDrafts", "document" )
    ];

    public static ImmutableArray<DraftEntry> Commit { get; } = [
        ( Apply, "ApplyAllSourceDrafts", "merge" )
    ];

    public static ImmutableArray<DraftEntry> Reset { get; } = [
        ( Discard, "DiscardActiveDraft", "restore" )
    ];

    public static ( ConsoleKey Key, bool Shift ) Shortcut( string id ) => id switch
    {
        Undo => ( ConsoleKey.Z, false ),
        Redo => ( ConsoleKey.Z, true ),
        Apply => ( ConsoleKey.Enter, false ),
        _ => throw new ArgumentOutOfRangeException( nameof( id ) )
    };

    public void Register<T>( CommandRegistry<T> router, DraftActions actions ) where T : ICommandDeclaration
    {
        router.Register( Pending, actions.Open, PendingUnavailable );
        router.Register( Selected, actions.ApplySelected, SelectedUnavailable );
        router.Register( Apply, actions.ApplyAll, ApplyUnavailable );
        router.Register( Discard, () => DiscardAsync( actions.Refresh ), DiscardUnavailable );
        router.Register( Undo, () => actions.History( false ), () => HistoryUnavailable( false ) );
        router.Register( Redo, () => actions.History( true ), () => HistoryUnavailable( true ) );
    }

    public static SourceBuffer? ActiveDraft( EditingSession session, bool pdfFocused ) =>
        !pdfFocused && session.FindBuffer( session.Workspace.ActiveSide, session.Workspace.ActivePath ) is { ReadOnly: false } buffer ? buffer : null;

    private string? ApplyUnavailable() => current()?.Editing is { } session
        ? rules.Unavailable( Apply, writes.Active, session, validation() ) : rules.Absent;

    private string? PendingUnavailable()
    {
        if ( current()?.Editing is not { } session )
            return rules.Absent;
        if ( writes.InProgress )
            return text( "WaitForTheCurrentFileWriteToFinish" );
        return session.Project.After is null ? text( "OpenARevisionEPUBFirst" ) : null;
    }

    private string? SelectedUnavailable() => PendingUnavailable() ?? selectionUnavailable() ??
        ( current()?.Editing?.HasDrafts == true ? null : text( "NoPendingDrafts" ) );

    private string? DiscardUnavailable()
    {
        if ( current()?.Editing is not { } session )
            return rules.Absent;
        if ( writes.InProgress )
            return text( "WaitForTheCurrentFileWriteToFinish" );
        return ActiveDraft( session, pdfFocused() )?.Modified == true ? null : text( "TheActiveResourceHasNoDraftToDiscard" );
    }

    private Task DiscardAsync( Func<Task> refresh )
    {
        if ( current()?.Editing is not { } session || ActiveDraft( session, pdfFocused() ) is not { Modified: true } buffer )
            return Task.CompletedTask;
        buffer.Discard();
        return refresh();
    }

    private string? HistoryUnavailable( bool redo )
    {
        if ( current()?.Editing is not { } session )
            return rules.Absent;
        var step = session.DescribeHistory( ActiveDraft( session, pdfFocused() ), redo );
        if ( step.CanStep )
            return null;
        if ( step.Scope == HistoryScope.PendingDrafts )
            return DraftPolicy.HistoryBlocked( session.Buffers );
        return redo ? text( "NoActiveDraftEditToRedoApplyDiscardDrafts" ) : text( "NoActiveDraftEditToUndoApplyDiscardDrafts" );
    }
}
