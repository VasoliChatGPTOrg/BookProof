using System.Collections.Immutable;
using AngleSharp.Dom;
using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Notes;
using Vipl.BookProof.TestFixtures;
using Vipl.BookProof.UI.Dialogs;
using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

// #646 and #581. The commands of the module run here without a window, on a selection in the draft of a real book. A check answers
// their dialogs, and the log keeps what the commands asked and reported in the order in which they did it.
public sealed partial class RichContentSuite
{
    private static async Task<CommandWorkspace> WorkspaceAsync( string markup ) => new( ( await OpenChapterAsync( markup ) ).Session );

    private sealed class CommandWorkspace : SelectedContent, IRichContentHost<object>, IRichContentDialogs<object>, IDisposable
    {
        private DesignDocument? _document;

        public CommandWorkspace( EditingSession session ) : base( session, Chapter, TestContext.Current.CancellationToken )
        {
            Commands = new( this );
            Commands.Register( Router );
        }

        public CommandRegistry<ICommandDeclaration> Router { get; } = new( () => null, () => [] );

        public RichContentCommands<object> Commands { get; }

        /// <summary>The user's answer to a dialog that shows this request. A null cancels it.</summary>
        public Func<object?, object?> Answer { get; set; } = _ => null;

        public string? Refusal { get; set; }

        public Func<string[], string?> ElementRefusal { get; set; } = _ => null;

        public string[] Labels { get; set; } = [];

        public Dictionary<string, bool?> Toggles { get; } = [];

        public object Owner => this;

        public IRichContentDialogs<object> Dialogs => this;

        public override DocumentSelection? DesignRange => Anchor == Active ? null : new( Location( Anchor ), Location( Active ) );

        public IElement? SelectedElement => Document.ElementAtSourceOffset( Active );

        public ListSelectionState SelectedLists => ListSelectionState.Read( Document, new( Location( Anchor ), Location( Active ) ) );

        private DesignDocument Document
        {
            get
            {
                if ( _document?.ReadFrom( Buffer.Draft ) != true )
                {
                    _document?.Dispose();
                    _document = new( Buffer.Draft );
                }
                return _document;
            }
        }

        private DocumentLocation Location( int offset ) => Document.LocationAtSource( BookSide.Revision, Chapter, offset );

        /// <summary>The state of the editor refuses the commands before they look at the selection.</summary>
        public async Task AssertReadOnlyAsync( params string[] commands )
        {
            Refusal = "read-only";
            foreach ( var id in commands )
            {
                Assert.Equal( Refusal, Router.Unavailable( id ) );
                Assert.Equal( Refusal, await Router.ExecuteAsync( id ) );
            }
            Refusal = null;
        }

        /// <summary>The log since the last call, so that each step of a check names only its own lines.</summary>
        public string[] Shown() => TakeShown( Log );

        public string? EditingUnavailable() => Refusal;

        public string? ElementsUnavailable( string[] elements ) => ElementRefusal( elements );

        public Task<string[]> PrintedLabelsAsync( int scanPage ) => Task.FromResult( Labels );

        public void ShowDesignRange( SourceBuffer buffer ) => Log.Add( "range" );

        public void ShowToggle( string command, bool? shown ) => Toggles[ command ] = shown;

        public Task RefreshAfterStructureChangeAsync()
        {
            Log.Add( "refresh" );
            return Task.CompletedTask;
        }

        public void Dispose() => _document?.Dispose();

        public ImageFiles Images => throw new InvalidOperationException();

        public Task<TResult> ShowAsync<TResult>( object owner, DialogView view ) => throw new CheckFailedException( view.Name + " needs a window" );

        private T? Ask<T>( string dialog, object? request )
        {
            Log.Add( dialog );
            return ( T? ) Answer( request );
        }

        public Task<LinkEdit?> LinkAsync( object owner, LinkDialogRequest request ) => Task.FromResult( Ask<LinkEdit>( "link", request ) );

        public Task<string?> CrossReferenceAsync( object owner, IReadOnlyList<CrossReferenceTarget> targets ) => Task.FromResult( Ask<string>( "cross-reference", targets ) );

        public Task<ImageDialogChoice?> ImageAsync( object owner, ImageDialogRequest request ) => Task.FromResult( Ask<ImageDialogChoice>( "image", request ) );

        public Task<string?> ImageAlignmentAsync( object owner ) => Task.FromResult( Ask<string>( "image-alignment", null ) );

        public Task<TableEdit?> TableAsync( object owner, SourceTableTarget target, TableOperation initial ) => Task.FromResult( Ask<TableEdit>( "table " + initial, target ) );

        public Task<string?> CaptionAsync( object owner, CaptionTarget target ) => Task.FromResult( Ask<string>( "caption", target ) );

        public Task<FootnoteEdit?> FootnoteAsync( object owner, SourceFootnoteTarget target, bool canSet ) => Task.FromResult( Ask<FootnoteEdit>( "note in " + target.NotePath, target ) );

        public Task<PageMarkerEdit?> PageMarkerAsync( object owner, SourcePageMarkerTarget target, bool canSet ) =>
            Task.FromResult( Ask<PageMarkerEdit>( "page " + target.Label, target ) );

        public Task<ImmutableHashSet<string>?> FootnoteNumberingAsync( object owner, Func<IReadOnlySet<string>, FootnoteNumberingPreview> preview ) =>
            Task.FromResult( Ask<ImmutableHashSet<string>>( "numbering", preview( ImmutableHashSet<string>.Empty ) ) );

        public Task<string?> IndexEntryAsync( object owner, SourceIndexTarget target ) => Task.FromResult( Ask<string>( "index entry " + target.Term, target ) );

        public Task<string?> AnchorAsync( object owner, string path, ImmutableHashSet<string> usedIds, string suggested ) => Task.FromResult( Ask<string>( suggested, usedIds ) );

        public Task<bool> GeneratedListAsync( object owner, string title, string message, IReadOnlyList<string> lines ) =>
            Task.FromResult( Ask<object>( title, lines ) is not null );

        public Task NoticeAsync( object owner, string title, string message ) => Task.FromResult( Ask<object>( message, null ) );

        public Task<bool> ConfirmRemovalAsync( object owner, string name, string title, string message ) => Task.FromResult( Ask<object>( message, name ) is not null );
    }
}
