using AngleSharp.Dom;
using System.Xml;
using Change = Vipl.BookProof.Core.ElementChange<Vipl.BookProof.Core.HtmlTransformFinding, Vipl.BookProof.Core.HtmlTransformPreview.Step>;

namespace Vipl.BookProof.Core;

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
    /// <summary>The attributes whose value may point at an element of a document by its id.</summary>
    private static readonly string[] LinkAttributes = [ "href", "xlink:href" ];

    /// <summary>The attribute by which an NCX navigation point or page target names its place in a content document.</summary>
    private const string NcxTargetAttribute = "src";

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
        var targets = new Dictionary<( string, string ), string>();
        AddLinkTargets( targets, sources, LinkAttributes, ct );
        AddLinkTargets( targets, references ?? [], [ .. LinkAttributes, NcxTargetAttribute ], ct );
        var run = new HtmlTransformRun( new( rules.Rules, HtmlTransformRuleSet.Problem, paths ), targets );
        run.Changes.ReadEach( sources, ( document, source ) => run.Read( document, source, ct ), ct );
        return new( owner, rules, run.Changes.Complete( sources ), run.Elements );
    }

    /// <summary>The NCX files of a book, which name places in its content documents without being content themselves.</summary>
    internal static TransformSource[] NavigationSources( IReadOnlyDictionary<string, ImmutableArray<byte>> resources ) =>
    [
        .. resources
            .Where( resource => resource.Key.EndsWith( EpubFormat.NcxExtension, StringComparison.OrdinalIgnoreCase ) )
            .OrderBy( resource => resource.Key, StringComparer.Ordinal )
            .Select( resource => new TransformSource( resource.Key, System.Text.Encoding.UTF8.GetString( resource.Value.AsSpan() ) ) )
    ];

    /// <summary>
    /// Adds every element id a link in the sources points to, by document path and id, with the first source that
    /// links to it. A source that is not well-formed contributes no link here; a document is refused when a rule reads it.
    /// </summary>
    private static void AddLinkTargets( Dictionary<( string Path, string Id ), string> targets, IEnumerable<TransformSource> sources, string[] attributes, CancellationToken ct )
    {
        foreach ( var source in sources )
        {
            try
            {
                foreach ( var link in SourceXml.Read( source.Source, ct ).SelectMany( element => element.Attributes ).Where( attribute => attributes.Contains( attribute.Name ) ) )
                {
                    var fragment = link.Value.IndexOf( '#' );
                    if ( fragment < 0 || fragment == link.Value.Length - 1 || Book.IsRemote( link.Value ) )
                        continue;
                    var path = fragment == 0 ? source.Path : Book.ResolvePath( source.Path, link.Value );
                    targets.TryAdd( ( path, Uri.UnescapeDataString( link.Value[ ( fragment + 1 ) .. ] ) ), source.Path );
                }
            }
            catch ( Exception error ) when ( error is XmlException or InvalidDataException )
            {
            }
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
                throw new InvalidDataException( ErrorText.Format( ErrorText.Message, source.Path, error.Message ), error );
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
                        Label( element ),
                        element.Start,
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
            IEnumerable<string?> ids = operation.Kind switch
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

        /// <summary>An element's name with its id and classes, as Structure shows elements.</summary>
        private static string Label( SourceElement element )
        {
            var label = element.Name + ( element.Id is { Length: > 0 } id ? "#" + id : "" );
            return element.Attribute( MarkupAttributes.Class, "" ) is { } classes
                ? label + string.Concat( classes.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ).Select( name => "." + name ) )
                : label;
        }
    }

    /// <summary>The selectors of both kinds over one document; each reader is built on first use and nothing is loaded.</summary>
    private sealed class DocumentSelectors( TransformSource source )
    {
        private DesignDocument? _model;
        private StructureDocument? _structure;

        /// <summary>The offsets of the start tags of the elements a rule selects, in document order.</summary>
        internal IEnumerable<int> Select( HtmlTransformRule rule ) => ( rule.UsesXPath ? ByXPath( rule.Selector ) : BySelector( rule.Selector ) ).Distinct().Order();

        private IEnumerable<int> BySelector( string selector ) => ( _model ??= new( source.Source ) ).Document.QuerySelectorAll( selector )
            .Select( DesignDocument.SourceStart )
            .OfType<int>();

        private IEnumerable<int> ByXPath( string expression )
        {
            List<StructureDocumentProblem> unreadable = [];
            _structure ??= StructureDocument.Read( new( source.Path, source.Source ), unreadable ) ?? throw new InvalidDataException( unreadable[ 0 ].Message );
            return [ .. StructureXPath.Parse( expression ).SelectElements( _structure.Root ).Select( element => _structure.Describe( element ).SourceOffset ) ];
        }
    }
}
