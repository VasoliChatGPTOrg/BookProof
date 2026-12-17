using Vipl.BookProof.BlockEditing.Localization;

namespace Vipl.BookProof.BlockEditing;

public static class ElementEdits
{
    extension( EditingSession session )
    {
        /// <summary>Writes an element's attributes and the references to a renamed ID as one undoable revision transaction.</summary>
        public Task EditElementAttributesAsync( AttributeTarget target, ImmutableArray<ElementAttribute> desired, CancellationToken ct = default )
        {
            var profile = session.Project.Profile;
            return session.ReplaceRevisionAsync( ( book, token ) => ElementAttributes.ApplyAsync( book, target, desired, profile, token ), BlockEditingErrors.TheElementChangedBeforeItsAttributesWereApplied, ct );
        }

        public async Task<SourceStructureResult> RemoveElementAsync( SourceBuffer buffer, int anchor, int active, string tag, string selectTarget, string staleContext, CancellationToken ct )
        {
            session.RequireRevisionContent( buffer );
            var profile = session.Project.Profile;
            SourceStructureResult? result = null;
            await session.ReplaceRevisionAsync( async ( book, token ) =>
                {
                    var path = buffer.Path;
                    result = SourceTags.RemoveElement( book, path, anchor, active, tag, selectTarget, token );
                    var existing = EditConformance.Findings( book, profile, token );
                    var edited = await book.ApplyTextSourcesAsync( [ new TextResourceEdit( path, result.Text ) ], token ).ConfigureAwait( false );
                    EditConformance.ThrowIfIntroduced( existing, edited, profile, token );
                    return edited;
                },
                staleContext,
                ct );
            return result ?? throw new InvalidOperationException( staleContext );
        }
    }
}
