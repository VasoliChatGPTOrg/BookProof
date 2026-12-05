using AngleSharp.Dom;
using System.Xml;

namespace Vipl.BookProof.Core;

/// <summary>
/// Runs ordered CSS transform rules as a dry run over copies of the given sources. Each enabled rule selects elements
/// with a local selector parser and changes their style attributes in order, so a later rule reads what an earlier one
/// declared. Every change is listed with the value the cascade gave before and gives after, read from the book's own
/// stylesheets; nothing is fetched or run, no stylesheet is edited, and the sources given are never changed.
/// </summary>
public static class CssTransformPipeline
{
    private static readonly IReadOnlyDictionary<string, ImmutableArray<byte>> NoResources = ImmutableDictionary<string, ImmutableArray<byte>>.Empty;

    /// <param name="documents">The XHTML content documents the rules may change, each under its own path.</param>
    /// <param name="resources">The book's resources by path, from which each document's stylesheets are read; none when omitted.</param>
    /// <exception cref="BookOperationRefusedException">An enabled rule cannot run, lists a resource that is not given or selects too many elements.</exception>
    /// <exception cref="InvalidDataException">A source in a rule's scope is not well-formed XML.</exception>
    public static CssTransformPreview Preview( CssTransformRuleSet rules, IReadOnlyList<TransformSource> documents,
        IReadOnlyDictionary<string, ImmutableArray<byte>>? resources = null, CancellationToken ct = default ) => Run( rules, documents, resources ?? NoResources, null, ct );

    /// <param name="owner">The session whose revision the documents come from; only it may apply the preview.</param>
    internal static CssTransformPreview Run( CssTransformRuleSet rules, IReadOnlyList<TransformSource> documents, IReadOnlyDictionary<string, ImmutableArray<byte>> resources,
        EditingSession? owner, CancellationToken ct )
    {
        ArgumentNullException.ThrowIfNull( rules );
        var ( sources, paths ) = TransformPipeline.Sources( documents );
        ImmutableArray<CssTransformRule> enabled = [ .. rules.Rules.Where( rule => rule.Enabled ) ];
        foreach ( var rule in enabled )
        {
            if ( CssTransformRuleSet.Problem( rule ) is { } problem )
            {
                throw new BookOperationRefusedException( problem );
            }

            TransformPipeline.RequireListedDocuments( rule.Name, rule.Scope, paths );
        }

        var run = new CssTransformRun( enabled );
        for ( var document = 0; document < sources.Length; document ++ )
        {
            ct.ThrowIfCancellationRequested();
            if ( enabled.Any( rule => rule.Scope.Includes( sources[ document ].Path ) ) )
            {
                run.Read( document, sources[ document ], resources, ct );
            }
        }

        return run.Complete( rules, sources, owner );
    }

    /// <summary>What one preview accumulates: the changes of every document and what each rule selected and changed.</summary>
    private sealed class CssTransformRun( ImmutableArray<CssTransformRule> rules )
    {
        /// <summary>A change before the preview numbers it: where it sorts, what it shows and the earlier changes it reads.</summary>
        private sealed record Change( int Rule, int Document, int Sequence, CssTransformFinding Finding, CssTransformPreview.Step Step, ImmutableArray<Change> Reads );

        /// <summary>An element some rule changed: its place among the preview's elements, its declarations now and the last change of each property.</summary>
        private sealed class ElementState( int index, ImmutableArray<InlineDeclaration> original )
        {
            internal int Index { get; } = index;

            internal List<InlineDeclaration> Declarations { get; } = [ .. original ];

            internal List<( string Property, Change Change )> Changed { get; } = [];

            internal InlineDeclaration? Declared( string property ) => Declarations.LastOrDefault( declaration => InlineStyle.SameProperty( declaration.Property, property ) );

            internal IEnumerable<Change> LastChanges( params string[] properties ) => properties
                .Select( property => Changed.LastOrDefault( entry => InlineStyle.SameProperty( entry.Property, property ) ).Change )
                .OfType<Change>()
                .Distinct();
        }

        private readonly List<Change> _changes = [];
        private readonly List<CssTransformPreview.StyledElement> _elements = [];
        private readonly int[] _selected = new int[ rules.Length ];

        /// <summary>Runs every rule in scope over one document, in rule order, on a model that is discarded afterwards.</summary>
        internal void Read( int document, TransformSource source, IReadOnlyDictionary<string, ImmutableArray<byte>> resources, CancellationToken ct )
        {
            try
            {
                foreach ( var _ in SourceTextRuns.Scan( source.Source, ct ) )
                {
                }
            }
            catch ( XmlException error )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.Message, source.Path, error.Message ), error );
            }

            using var model = DesignDocument.WithResources( source.Source, source.Path, resources );
            var cascade = CssInspection.StylesheetCascade( model, source.Path );
            var states = new Dictionary<IElement, ElementState>();
            var sequence = 0;
            for ( var rule = 0; rule < rules.Length; rule ++ )
            {
                if ( !rules[ rule ].Scope.Includes( source.Path ) )
                    continue;
                foreach ( var element in model.Document.QuerySelectorAll( rules[ rule ].Selector ).Where( element => Styleable( model, element ) ) )
                {
                    ct.ThrowIfCancellationRequested();
                    if ( ++ _selected[ rule ] > TransformPipeline.MaximumMatchesPerRule )
                    {
                        throw new BookOperationRefusedException( ErrorText.Format( ErrorText.TransformRuleTooManyMatches, rules[ rule ].Name, TransformPipeline.MaximumMatchesPerRule ) );
                    }

                    foreach ( var operation in rules[ rule ].Operations )
                    {
                        if ( Planned( states.GetValueOrDefault( element )?.Declarations ?? [ .. InlineStyle.Parse( element.GetAttribute( MarkupAttributes.Style ) ) ], operation ) is not { } planned )
                            continue;
                        if ( !states.TryGetValue( element, out var state ) )
                        {
                            var original = InlineStyle.Parse( element.GetAttribute( MarkupAttributes.Style ) );
                            state = states[ element ] = new( _elements.Count, original );
                            _elements.Add( new( document, DesignDocument.SourceStart( element )!.Value, original ) );
                        }

                        _changes.Add( Record( rule, document, sequence ++, source.Path, element, state, operation, planned, cascade ) );
                    }
                }
            }
        }

        internal CssTransformPreview Complete( CssTransformRuleSet set, ImmutableArray<TransformSource> sources, EditingSession? owner )
        {
            Change[] ordered = [ .. _changes.OrderBy( change => change.Rule ).ThenBy( change => change.Document ).ThenBy( change => change.Sequence ) ];
            var numbers = new Dictionary<Change, int>( ReferenceEqualityComparer.Instance );
            foreach ( var change in ordered )
            {
                numbers[ change ] = numbers.Count + 1;
            }

            ImmutableArray<CssTransformFinding> findings = [ .. ordered.Select( change => change.Finding with
            {
                Number = numbers[ change ],
                DependsOn = [ .. change.Reads.Select( read => numbers[ read ] ).Order() ]
            } ) ];
            ImmutableArray<CssTransformResource> resources = [ .. sources.Select( ( source, document ) => new CssTransformResource( source.Path, source.Source, ordered.Count( change => change.Document == document ) ) ) ];
            ImmutableArray<CssTransformRuleSummary> summaries = [ .. rules.Select( ( rule, index ) => new CssTransformRuleSummary( rule.Id, rule.Name, _selected[ index ], ordered.Count( change => change.Rule == index ) ) ) ];
            return new( owner, set, resources, findings, [ .. _elements ], [ .. ordered.Select( change => change.Step ) ], summaries );
        }

        /// <summary>An element of the document's own body that has a start tag in the source; injected and head elements carry no style a reader sees.</summary>
        private static bool Styleable( DesignDocument model, IElement element ) => DesignDocument.SourceStart( element ) is not null && !model.IsInjectedStylesheet( element )
            && ( ReferenceEquals( element, model.Body ) || model.Body?.Contains( element ) == true );

        /// <summary>What an operation does to an element's declarations as they stand, or null when it changes nothing there.</summary>
        private static ( ImmutableArray<string> Removes, InlineDeclaration? Sets )? Planned( IReadOnlyList<InlineDeclaration> declarations, CssStyleOperation operation )
        {
            var declared = declarations.LastOrDefault( declaration => InlineStyle.SameProperty( declaration.Property, operation.Property ) );
            switch ( operation.Kind )
            {
                case CssStyleOperationKind.Set:
                    return declared is not null && declared.Value == operation.Value && declared.Important == operation.Important
                        && declarations.Count( declaration => InlineStyle.SameProperty( declaration.Property, operation.Property ) ) == 1
                        ? null
                        : ( [], new( declared?.Property ?? operation.Property, operation.Value, operation.Important ) );
                case CssStyleOperationKind.Remove:
                    return declared is null ? null : ( [ operation.Property ], null );
                case CssStyleOperationKind.RenameProperty:
                    return declared is null ? null : ( [ operation.Property ], declared with
                    {
                        Property = operation.Replacement
                    } );
                default:
                    return declared is null || !SameValue( declared.Value, operation.Value ) || declared.Value == operation.Replacement ? null : ( [], declared with
                    {
                        Value = operation.Replacement
                    } );
            }
        }

        /// <summary>Whether two values read the same: letter case and the amount of white space do not tell values apart.</summary>
        private static bool SameValue( string first, string second ) =>
            string.Equals( string.Join( ' ', first.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) ),
                string.Join( ' ', second.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) ),
                StringComparison.OrdinalIgnoreCase );

        /// <summary>Applies a planned operation to the element's declarations and lists it with the cascade before and after.</summary>
        private Change Record( int rule,
            int document,
            int sequence,
            string path,
            IElement element,
            ElementState state,
            CssStyleOperation operation,
            ( ImmutableArray<string> Removes, InlineDeclaration? Sets ) planned,
            Func<IElement, string, CssDeclaration?> cascade )
        {
            var result = planned.Sets?.Property ?? operation.Property;
            var before = state.Declared( operation.Property );
            var effectiveBefore = Effective( before, cascade( element, operation.Property ) );
            ImmutableArray<Change> reads = [ .. state.LastChanges( operation.Property, result ) ];
            InlineStyle.Apply( state.Declarations, planned.Removes, planned.Sets );
            var after = planned.Sets is null ? null : state.Declared( result );
            var finding = new CssTransformFinding( 0,
                rules[ rule ].Id,
                path,
                CssInspection.Label( element ),
                DesignDocument.SourceStart( element )!.Value,
                operation.Kind,
                operation.Property,
                result,
                before?.Shown,
                after?.Shown,
                effectiveBefore,
                Effective( after, cascade( element, result ) ),
                [] );
            var change = new Change( rule, document, sequence, finding, new( state.Index, planned.Removes, planned.Sets ), reads );
            state.Changed.Add( ( operation.Property, change ) );
            if ( !InlineStyle.SameProperty( result, operation.Property ) )
            {
                state.Changed.Add( ( result, change ) );
            }

            return change;
        }

        /// <summary>The cascade between an element's own declaration and the winning stylesheet declaration: only an important stylesheet declaration beats an unimportant own one.</summary>
        private static CssEffectiveValue? Effective( InlineDeclaration? own, CssDeclaration? stylesheet )
        {
            if ( own is null || ( stylesheet is { Important: true } && !own.Important ) )
                return stylesheet is null ? null : new( stylesheet.Value, stylesheet.Important, stylesheet.Selector );
            return new( own.Value, own.Important, CssEffectiveValue.StyleAttribute );
        }
    }
}
