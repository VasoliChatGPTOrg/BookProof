using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Synchronization;

public readonly record struct SyncOption<T>( string Id, string LabelKey, T Value ) where T : Enum;

/// <summary>Cross-source synchronization is independent of the active workspace and of scrolling inside a split editor.</summary>
public sealed class SyncCommands( Action<SynchronizationMode> selectMode, Action<SyncPanes> selectGroup )
{
    public const string Locked = "sync-locked";
    public const string Manual = "sync-manual";
    public const string Now = "sync-now";
    public const string Books = "sync-books";
    public const string PdfOriginal = "sync-pdf-original";
    public const string PdfRevision = "sync-pdf-revision";
    public const string All = "sync-all";
    public const string Smooth = "sync-smooth";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Alignment { get; } = [
        ( Locked, "LockedSynchronizationFollowNavigation", "lock" ),
        ( Manual, "ManualSynchronizationKeepIndependentPositions", "unlink" ),
        ( Now, "SyncNowFromTheActiveSource", "sync" ),
        ( Books, "SyncGroupOriginalRevision", "sync" ),
        ( PdfOriginal, "SyncGroupPDFOriginal", "sync" ),
        ( PdfRevision, "SyncGroupPDFRevision", "sync" ),
        ( All, "SyncGroupPDFOriginalRevision", "sync" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Scrolling { get; } = [
        ( Smooth, "SmoothSynchronizedScrolling", "sync" )
    ];

    public static ImmutableArray<SyncOption<SynchronizationMode>> Modes { get; } = [
        new( Locked, "SyncLockedMenu", SynchronizationMode.Locked ),
        new( Manual, "SyncManualMenu", SynchronizationMode.Manual )
    ];

    public static ImmutableArray<SyncOption<SyncPanes>> Groups { get; } = [
        new( Books, "SyncBooksLabel", SyncPanes.Books ),
        new( PdfOriginal, "SyncPdfOriginalLabel", SyncPanes.Pdf | SyncPanes.Original ),
        new( PdfRevision, "SyncPdfRevisionLabel", SyncPanes.Pdf | SyncPanes.Revision ),
        new( All, "SyncAllLabel", SyncPanes.All )
    ];

    public void Register<T>( CommandRegistry<T> router, Func<Task> synchronize, Func<string?> unavailable, Action toggleSmooth )
        where T : ICommandDeclaration
    {
        router.RegisterGroup( () =>
        {
            foreach ( var mode in Modes )
            {
                router.Register( mode.Id, () => selectMode( mode.Value ) );
            }
            foreach ( var group in Groups )
            {
                router.Register( group.Id, () => selectGroup( group.Value ) );
            }

            router.Register( Now, synchronize, unavailable );
            router.Register( Smooth, toggleSmooth );
        } );
    }
}
