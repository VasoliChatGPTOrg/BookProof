using System.Text;
using System.Xml;
using Vipl.BookProof.BookModel.Localization;
using Change = Vipl.BookProof.Preparation.ElementChange<Vipl.BookProof.Preparation.HtmlTransformFinding, Vipl.BookProof.Preparation.HtmlTransformPreview.Step>;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// Runs ordered HTML transform rules as a dry run over copies of the given sources. Each enabled rule selects elements
/// in the body of a document as it reads before any rule runs, by a CSS selector or an XPath expression, and changes
/// them in rule order; an element an earlier rule removed or unwrapped is not changed again. A change that would take
/// away an id a link in the given documents, or an entry of the book's NCX, points to is listed as one that cannot be
/// accepted. Nothing is fetched or
/// run, and the sources given are never changed.
/// </summary>
public static class HtmlTransformPipeline
{
    /// <param name="rules">The rules, run in the order listed.</param>
    /// <param name="documents">The XHTML content documents of the book, each under its own path; links in all of them are honoured.</param>
    /// <param name="references">
    /// Sources that are never changed but whose references are honoured (#586): the book's NCX files and content
    /// documents the rules do not run over, each under its own path. An id one of them points to is protected like
    /// the target of a link in a given document.
    /// </param>
    /// <param name="ct">Cancels the dry run.</param>
    /// <exception cref="BookOperationRefusedException">An enabled rule cannot run, lists a resource that is not given or selects too many elements.</exception>
    /// <exception cref="InvalidDataException">A source in a rule's scope is not well-formed XML.</exception>
    public static HtmlTransformPreview Preview( HtmlTransformRuleSet rules, IReadOnlyList<TransformSource> documents, IReadOnlyList<TransformSource>? references = null, CancellationToken ct = default )
        => Run( rules, documents, references, null, ct );

    /// <param name="rules">As for <see cref="Preview"/>.</param>
    /// <param name="documents">As for <see cref="Preview"/>.</param>
    /// <param name="references">As for <see cref="Preview"/>.</param>
    /// <param name="owner">The session whose revision the documents come from; only it may apply the preview.</param>
    /// <param name="ct">Cancels the dry run.</param>
    internal static HtmlTransformPreview Run( HtmlTransformRuleSet rules, IReadOnlyList<TransformSource> documents, IReadOnlyList<TransformSource>? references, EditingSession? owner, CancellationToken ct )
    {
        ArgumentNullException.ThrowIfNull( rules );
        var ( sources, paths ) = TransformPipeline.Sources( documents );
        var targets = LinkTargets( sources, references ?? [], ct );
        var navigation = sources.FirstOrDefault( source => source.IsNavigationDocument );
        if ( navigation is not null )
        {
            if ( rules.Rules.Any( rule => rule is { Enabled: true, Scope.Kind: TransformScopeKind.ListedResources } && rule.Scope.Includes( navigation.Path ) ) )
            {
                throw new BookOperationRefusedException( ErrorText.Format( PreparationText.HtmlTransformNavigationDocumentReadOnly, navigation.Path ) );
            }

            sources = sources.Remove( navigation );
            paths.Remove( navigation.Path );
        }

        var run = new HtmlTransformRun( new( rules.Rules, HtmlTransformRuleSet.Problem, paths ), targets );
        run.Changes.ReadEach( sources, ( document, source ) => run.Read( document, source, ct ), ct );
        return new( owner, rules, run.Changes.Complete( sources ), run.Elements )
        {
            Navigation = owner is null ? null : new( documents, [ .. references ?? [] ] )
        };
    }

    /// <summary>Read-only NCX sources, including the manifest's NCX when its path does not use the usual extension.</summary>
    internal static TransformSource[] NavigationSources( IReadOnlyDictionary<string, ImmutableArray<byte>> resources, string? manifestNcxPath ) =>
    [
        .. resources
            .Where( resource => resource.Key == manifestNcxPath || resource.Key.EndsWith( EpubFormat.NcxExtension, StringComparison.OrdinalIgnoreCase ) )
            .OrderBy( resource => resource.Key, StringComparer.Ordinal )
            .Select( resource => new TransformSource( resource.Key, DecodeNcx( resource.Key, resource.Value ) )
            {
                IsNcxDocument = true
            } )
    ];

    private static string DecodeNcx( string path, ImmutableArray<byte> bytes )
    {
        try
        {
            return Book.Decode( bytes );
        }
        catch ( Exception error ) when ( error is DecoderFallbackException or InvalidDataException )
        {
            throw UnreadableNavigation( path );
        }
    }

    private static BookOperationRefusedException UnreadableNavigation( string path ) =>
        new( ErrorText.Format( PreparationText.HtmlTransformNavigationCannotBeRead, path ) );

    /// <summary>Resolve the same targets for preview and for documents changed since preview.</summary>
    internal static Dictionary<( string Path, string Id ), string> LinkTargets( IEnumerable<TransformSource> documents, IEnumerable<TransformSource> references, CancellationToken ct )
    {
        var targets = new Dictionary<( string, string ), string>();
        AddLinkTargets( targets, documents, includeSource: false, ct );
        AddLinkTargets( targets, references, includeSource: true, ct );
        return targets;
    }

    /// <summary>
    /// Adds every element id a link in the sources points to, by document path and id, with the first source that
    /// links to it. Unreadable EPUB navigation refuses the transform because its targets cannot be checked. Other
    /// malformed documents are refused when a rule needs to edit them.
    /// </summary>
    private static void AddLinkTargets( Dictionary<( string Path, string Id ), string> targets, IEnumerable<TransformSource> sources, bool includeSource, CancellationToken ct )
    {
        foreach ( var source in sources )
        {
            try
            {
                foreach ( var attribute in SourceXml.Read( source.Source, ct ).SelectMany( element => element.Attributes ) )
                {
                    if ( attribute is { Local: MarkupAttributes.Href, Namespace: "" or XmlNamespaces.Xlink } ||
                        includeSource && attribute is { Local: MarkupAttributes.Src, Namespace: "" } )
                    {
                        AddLinkTarget( targets, source, attribute.Value.Trim() );
                    }
                }
            }
            catch ( Exception error ) when ( error is XmlException or InvalidDataException )
            {
                if ( source is { IsNavigationDocument: true } or { IsNcxDocument: true } )
                {
                    throw UnreadableNavigation( source.Path );
                }
            }
        }
    }

    private static void AddLinkTarget( Dictionary<( string Path, string Id ), string> targets, TransformSource source, string reference )
    {
        if ( !reference.Contains( '#' ) || Book.IsRemote( reference ) )
            return;
        try
        {
            if ( SourceNavigation.ResolveLocal( source.Path, reference ) is { Fragment: { } fragment } target )
            {
                targets.TryAdd( ( target.Path, fragment ), source.Path );
            }
        }
        catch ( InvalidDataException ) when ( source is { IsNavigationDocument: false, IsNcxDocument: false } )
        {
            // A path outside the book cannot target a local id. Later links in the same chapter still can.
        }
    }

    /// <summary>What one preview accumulates: the changes of every document and what each rule selected and changed.</summary>
    private sealed class HtmlTransformRun( ElementTransformRun<HtmlTransformRule, HtmlTransformFinding, HtmlTransformPreview.Step> changes, Dictionary<( string Path, string Id ), string> linkTargets )
    {
        private readonly List<( int Resource, SourceElement Element )> _elements = [];

        internal ElementTransformRun<HtmlTransformRule, HtmlTransformFinding, HtmlTransformPreview.Step> Changes => changes;

        /// <summary>The elements some change changes, in the order first changed; a change names its element by its place here.</summary>
        internal ImmutableArray<( int Resource, SourceElement Element )> Elements => [ .. _elements ];

        /// <summary>Runs every rule in scope over one document, in rule order, selecting in the document as the source holds it.</summary>
        internal void Read( int document, TransformSource source, CancellationToken ct )
        {
            Dictionary<int, SourceElement> elements;
            try
            {
                elements = SourceXml.Read( source.Source, ct ).ToDictionary( element => element.Start );
            }
            catch ( XmlException error )
            {
                throw new InvalidDataException( ErrorText.Format( BookModelErrors.Message, source.Path, FailureReason.Of( error ) ), error );
            }

            var selectors = new DocumentSelectors( source );
            var edits = new Dictionary<int, ( int Index, HtmlElementEdit Edit, List<Change> Changes )>();
            List<SourceElement> removed = [];
            foreach ( var rule in changes.InScope( source.Path ) )
            {
                var operation = changes.Rules[ rule ].Operation!;
                foreach ( var start in selectors.Select( changes.Rules[ rule ] ) )
                {
                    if ( !elements.TryGetValue( start, out var element ) || !element.InBody )
                        continue;
                    changes.Select( rule, ct );
                    if ( removed.Any( gone => gone.Start < element.Start && element.End <= gone.End ) )
                        continue;
                    if ( !edits.TryGetValue( start, out var changed ) )
                    {
                        changed = ( _elements.Count, new( element, source.Source ), [] );
                    }

                    if ( !changed.Edit.Changes( operation ) )
                        continue;
                    if ( changed.Changes.Count == 0 )
                    {
                        edits[ start ] = changed;
                        _elements.Add( ( document, element ) );
                    }

                    var before = changed.Edit.Open();
                    var lost = LostTarget( source.Path, element, elements.Values, changed.Edit, operation );
                    changed.Edit.Apply( operation );
                    if ( changed.Edit.Removed )
                    {
                        removed.Add( element );
                    }

                    var finding = new HtmlTransformFinding( 0,
                        changes.Rules[ rule ].Id,
                        source.Path,
                        DocumentSelectors.Label( element ),
                        operation.Kind,
                        before,
                        changed.Edit.Open(),
                        lost?.Id,
                        lost?.LinkedFrom,
                        [] );
                    changed.Changes.Add( changes.Add( rule, document, finding, new( changed.Index, operation ), changed.Changes ) );
                }
            }
        }

        /// <summary>
        /// The id an operation would take away although a link points to it: the element's own id when its tags go, its id
        /// attribute is removed or rewritten, and also the ids inside it when the whole element goes.
        /// </summary>
        private ( string Id, string LinkedFrom )? LostTarget( string path, SourceElement element, IEnumerable<SourceElement> all, HtmlElementEdit edit, HtmlElementOperation operation )
        {
            var ids = operation.Kind switch
            {
                HtmlElementOperationKind.Remove => all.Where( inner => inner.Start >= element.Start && inner.End <= element.End ).OrderBy( inner => inner.Start ).Select( inner => inner.Id ),
                HtmlElementOperationKind.Unwrap => [ edit.Attribute( MarkupAttributes.Id ) ],
                HtmlElementOperationKind.SetAttribute or HtmlElementOperationKind.RemoveAttribute when operation.Name == MarkupAttributes.Id => [ edit.Attribute( MarkupAttributes.Id ) ],
                _ => []
            };
            return ids.OfType<string>()
                .Where( id => linkTargets.ContainsKey( ( path, id ) ) )
                .Select( id => ( ( string, string )? ) ( id, linkTargets[ ( path, id ) ] ) )
                .FirstOrDefault();
        }
    }
}
