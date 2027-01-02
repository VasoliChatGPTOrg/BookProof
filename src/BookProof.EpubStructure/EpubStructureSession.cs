using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.EpubNavigation.Localization;

namespace Vipl.BookProof.EpubStructure;

public sealed record EpubFileChange( string Path, string? Previous = null );

/// <summary>A name is chosen for a specific revision and tree selection. Core owns the undoable package transactions.</summary>
public sealed class EpubStructureSession : ISessionParticipant<EditingSession>
{
    private EditingSession? _session;

    internal Book? Revision => _session?.Project.After is { IsEpub: true } book ? book : null;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => _session = session;

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        // Commands read the live revision. Pending dialogs compare the original revision and change version.
    }

    public void Dispose() => _session = null;

    /// <summary>Offer a name that is free even if the selected folder changes while opening the dialog.</summary>
    internal static string SuggestChapterName( Book book )
    {
        var names = book.Resources.Keys.Select( path => Path.GetFileName( path ) ).ToHashSet( StringComparer.OrdinalIgnoreCase );
        const string stem = "new-document";
        var name = stem + EpubFormat.XhtmlExtension;
        for ( var suffix = 2; names.Contains( name ); suffix ++ )
        {
            name = FormattableString.Invariant( $"{stem}-{suffix}{EpubFormat.XhtmlExtension}" );
        }
        return name;
    }

    public async Task<EpubFileChange?> ChangeAsync( EpubFileAction action, Func<string?> selected,
        Func<string?, Task<( string Name, string? Title )?>> ask )
    {
        if ( _session is not { } session || Revision is not { } revision )
            return null;
        var path = selected();
        if ( path is null && action != EpubFileAction.Add )
            return null;

        switch ( action )
        {
            case EpubFileAction.Add:
            case EpubFileAction.Rename:
                var version = session.ChangeVersion;
                var original = action == EpubFileAction.Add ? null : Path.GetFileName( path );
                if ( await ask( original ) is not { } choice || choice.Name == original || _session is null )
                    return null;
                if ( !ReferenceEquals( session, _session ) || !ReferenceEquals( revision, session.Project.After )
                    || version != session.ChangeVersion || path != selected() )
                {
                    throw new BookOperationRefusedException( EpubNavigationErrors.TheFilesChangedBeforeTheOperationWasApplied );
                }
                if ( action == EpubFileAction.Rename )
                    return new( await session.RenameResourceAsync( path!, choice.Name ), path );

                var after = path is not null && revision.Documents.Any( document => document.Path == path )
                    ? path : revision.Documents is [ .., var last ] ? last.Path : null;
                return new( await session.AddDocumentAsync( choice.Name, choice.Title ?? "", after ) );
            case EpubFileAction.Remove:
                await session.RemoveResourceAsync( path! );
                break;
            case EpubFileAction.MoveUp:
            case EpubFileAction.MoveDown:
                await session.MoveInSpineAsync( path!, action == EpubFileAction.MoveUp ? - 1 : 1 );
                break;
            case EpubFileAction.MergeNext:
                return new( path!, ( await session.MergeWithNextAsync( path! ) ).From.Path );
            default:
                throw new ArgumentOutOfRangeException( nameof( action ) );
        }
        return new( path! );
    }
}
