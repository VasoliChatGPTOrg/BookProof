using System.Diagnostics;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// What one stage did in a dry run: its one-based number, whether it ran, the count of changes it made, the documents it
/// changed, and why it was refused when it was. A stage does not run when it is disabled or when an earlier stage was
/// refused.
/// </summary>
public sealed record AutomationStageResult( int Number, string Name, AutomationStageKind Kind, bool Ran, int Changes, ImmutableArray<string> ChangedPaths, string? Refusal );

/// <summary>The stage a dry run is about to run, for a progress display.</summary>
public sealed record AutomationProgress( int Stage, int StageCount, string Name );

/// <summary>
/// The dry run of an automation plan (#469): what each stage did and, for every document the plan changes, its source
/// before the first stage and after the last. Nothing is canonical until the session that made the preview applies it,
/// whole or with chosen stages, as one undoable step; a plan with a refused stage cannot be applied at all.
/// </summary>
public sealed class AutomationPreview : ITransformPreview
{
    private readonly IReadOnlyList<TransformSource> _sources;
    private readonly IReadOnlyDictionary<string, ImmutableArray<byte>> _resources;
    private readonly string? _manifestNcxPath;

    internal AutomationPreview( EditingSession? owner,
        AutomationPlan plan,
        ImmutableArray<AutomationStageResult> stages,
        ImmutableArray<SourceFileTransformation> files,
        IReadOnlyList<TransformSource> sources,
        IReadOnlyDictionary<string, ImmutableArray<byte>> resources,
        string? manifestNcxPath,
        ImmutableArray<AutomationChange> changes,
        ImmutableHashSet<AutomationChange> rejected,
        ImmutableHashSet<AutomationChange> leftOut )
    {
        Owner = owner;
        Plan = plan;
        Stages = stages;
        Files = files;
        _sources = sources;
        _resources = resources;
        _manifestNcxPath = manifestNcxPath;
        Changes = changes;
        Rejected = rejected;
        LeftOut = leftOut;
    }

    /// <summary>Every change the stages proposed in this run, in stage order; text and element stages list theirs (#598).</summary>
    public ImmutableArray<AutomationChange> Changes { get; }

    /// <summary>The changes the reviewer rejected; the run wrote none of them.</summary>
    public ImmutableHashSet<AutomationChange> Rejected { get; }

    /// <summary>The proposed changes the run did not write: the rejected ones and those that build on a rejected one.</summary>
    public ImmutableHashSet<AutomationChange> LeftOut { get; }

    /// <summary>
    /// The changes the run before this one wrote that this run no longer proposes, because an earlier rejection left different
    /// text for their stage; empty for a first run.
    /// </summary>
    public ImmutableArray<AutomationChange> NoLongerProposed { get; private init; } = [];

    /// <summary>The changes this run proposes that the run before it did not; empty for a first run.</summary>
    public ImmutableHashSet<AutomationChange> New { get; private init; } = [];

    /// <summary>Whether the run wrote a change it proposed.</summary>
    public bool Writes( AutomationChange change ) => Changes.Contains( change ) && !LeftOut.Contains( change );

    /// <summary>
    /// The plan run again with the given changes rejected (#598): each stage after a rejection reads the text the accepted
    /// changes leave, a change keeps its choice when it is proposed again, and what this run wrote but the new one no longer
    /// proposes, or what the new one newly proposes, is listed.
    /// </summary>
    /// <exception cref="OperationCanceledException">The run was canceled.</exception>
    public AutomationPreview Reconsider( IEnumerable<AutomationChange> rejected, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( rejected );
        var choice = rejected.ToImmutableHashSet();
        var next = AutomationPipeline.Run( Plan, _sources, _resources, Owner, null, ct, _manifestNcxPath, choice );
        var before = Changes.ToHashSet();
        return next.WithHistory( [ .. Changes.Where( change => Writes( change ) && !next.Changes.Contains( change ) ) ],
            [ .. next.Changes.Where( change => !before.Contains( change ) ) ] );
    }

    private AutomationPreview WithHistory( ImmutableArray<AutomationChange> noLongerProposed, ImmutableHashSet<AutomationChange> added ) =>
        new( Owner, Plan, Stages, Files, _sources, _resources, _manifestNcxPath, Changes, Rejected, LeftOut )
        {
            NoLongerProposed = noLongerProposed,
            New = added
        };

    private EditingSession? Owner { get; }

    EditingSession? ITransformPreview.Owner => Owner;

    private AutomationPlan Plan { get; }

    internal HtmlTransformNavigation? NavigationFor( int[]? acceptedStages ) =>
        Plan.Stages.Where( ( stage, index ) => stage is { Enabled: true, Kind: AutomationStageKind.Html } && ( acceptedStages is null || acceptedStages.Contains( index + 1 ) ) ).Any()
            ? new( _sources, [ .. HtmlTransformPipeline.NavigationSources( _resources, _manifestNcxPath ) ] )
            : null;

    public ImmutableArray<AutomationStageResult> Stages { get; }

    /// <summary>The documents the whole plan changes, each with its source before and after.</summary>
    public ImmutableArray<SourceFileTransformation> Files { get; }

    /// <summary>Why the plan cannot be applied: the refusal of its first refused stage, or null.</summary>
    public string? Refusal => Stages.FirstOrDefault( stage => stage.Refusal is not null )?.Refusal;

    /// <exception cref="BookOperationRefusedException">A stage of the plan was refused.</exception>
    public ImmutableArray<SourceFileTransformation> AcceptAll( CancellationToken ct = default ) => Refusal is { } refusal ? throw new BookOperationRefusedException( refusal ) : Files;

    /// <summary>
    /// The documents the plan changes when only the stages with the given one-based numbers run. A later stage reads what
    /// the earlier ones wrote, so the chosen stages are run again over the same sources rather than cut out of the result.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">A chosen stage is refused once the others are left out.</exception>
    public ImmutableArray<SourceFileTransformation> Accept( IEnumerable<int> numbers, CancellationToken ct = default )
    {
        var chosen = numbers.ToHashSet();
        var plan = new AutomationPlan( [ .. Plan.Stages.Select( ( stage, index ) => stage with
        {
            Enabled = stage.Enabled && chosen.Contains( index + 1 )
        } ) ] );
        return AutomationPipeline.Run( plan, _sources, _resources, Owner, null, ct, _manifestNcxPath, Rejected ).AcceptAll( ct );
    }
}

/// <summary>
/// Runs the stages of an automation plan in order as a dry run over copies of the given sources (#469). The rules are the
/// bounded text, CSS and HTML transform rules; nothing in a document is executed. A stage that cannot run stops the plan
/// there, and the preview says why.
/// </summary>
public static class AutomationPipeline
{
    /// <summary>The dry run of a plan over loose content documents and the resources its CSS stages read; nothing is written anywhere.</summary>
    /// <exception cref="OperationCanceledException">The run was canceled.</exception>
    public static AutomationPreview Preview( AutomationPlan plan, IReadOnlyList<TransformSource> documents, IReadOnlyDictionary<string, ImmutableArray<byte>>? resources = null,
        IProgress<AutomationProgress>? progress = null, CancellationToken ct = default ) =>
        Run( plan, documents, resources ?? ImmutableDictionary<string, ImmutableArray<byte>>.Empty, null, progress, ct );

    /// <param name="plan">The stages to run.</param>
    /// <param name="documents">The content documents of the book, by book path.</param>
    /// <param name="resources">The resources of the book, from which CSS stages read the cascade.</param>
    /// <param name="owner">The session whose revision the sources are, or null for loose sources.</param>
    /// <param name="progress">Told each stage before it runs.</param>
    /// <param name="ct">Cancels between stages and inside each stage's own pipeline.</param>
    /// <param name="manifestNcxPath">The NCX path declared by the EPUB package, if any.</param>
    /// <param name="rejected">The changes the reviewer rejected (#598); none of them, nor what builds on them, is written.</param>
    internal static AutomationPreview Run( AutomationPlan plan,
        IReadOnlyList<TransformSource> documents,
        IReadOnlyDictionary<string, ImmutableArray<byte>> resources,
        EditingSession? owner,
        IProgress<AutomationProgress>? progress,
        CancellationToken ct,
        string? manifestNcxPath = null,
        ImmutableHashSet<AutomationChange>? rejected = null )
    {
        rejected ??= [];
        var proposed = ImmutableArray.CreateBuilder<AutomationChange>();
        var leftOut = ImmutableHashSet.CreateBuilder<AutomationChange>();
        ArgumentNullException.ThrowIfNull( plan );
        var current = documents.ToDictionary( document => document.Path, document => document.Source, StringComparer.Ordinal );
        var written = new Dictionary<string, List<SourceCleanupPreview>>( StringComparer.Ordinal );
        var results = ImmutableArray.CreateBuilder<AutomationStageResult>( plan.Stages.Length );
        var refused = plan.Stages.Length > AutomationPlan.MaximumStages ? ErrorText.Format( PreparationText.AutomationPlanHasTooManyStages, AutomationPlan.MaximumStages ) : null;
        for ( var index = 0; index < plan.Stages.Length; index ++ )
        {
            ct.ThrowIfCancellationRequested();
            var stage = plan.Stages[ index ];
            if ( !stage.Enabled || refused is not null )
            {
                results.Add( new( index + 1, stage.Name, stage.Kind, false, 0, [], index == 0 ? refused : null ) );
                continue;
            }

            progress?.Report( new( index + 1, plan.Stages.Length, stage.Name ) );
            try
            {
                var ( changes, files, listed ) = RunStage( stage, index + 1, documents, current, resources, manifestNcxPath, rejected, ct );
                proposed.AddRange( listed.Proposed );
                leftOut.UnionWith( listed.LeftOut );
                foreach ( var file in files )
                {
                    current[ file.Path ] = file.After;
                    if ( !written.TryGetValue( file.Path, out var steps ) )
                    {
                        written.Add( file.Path, steps = [] );
                    }

                    steps.AddRange( file.Stages );
                }

                results.Add( new( index + 1, stage.Name, stage.Kind, true, changes, [ .. files.Select( file => file.Path ) ], null ) );
            }
            catch ( Exception error ) when ( error is BookOperationRefusedException or InvalidDataException )
            {
                refused = error.Message;
                results.Add( new( index + 1, stage.Name, stage.Kind, false, 0, [], refused ) );
            }
        }

        var changed = documents
            .Where( document => current[ document.Path ] != document.Source )
            .Select( document => new SourceFileTransformation( document.Path, document.Source, current[ document.Path ], [ .. written[ document.Path ] ] ) );
        return new( owner, plan, results.MoveToImmutable(), [ .. changed ], documents, resources, manifestNcxPath, proposed.ToImmutable(), rejected,
            leftOut.ToImmutable() );
    }

    private static ( int Changes, ImmutableArray<SourceFileTransformation> Files, AutomationStageChanges Listed ) RunStage( AutomationStage stage,
        int number,
        IReadOnlyList<TransformSource> documents,
        Dictionary<string, string> current,
        IReadOnlyDictionary<string, ImmutableArray<byte>> resources,
        string? manifestNcxPath,
        IReadOnlySet<AutomationChange> rejected,
        CancellationToken ct )
    {
        if ( stage.Scope.FirstOrDefault( path => !current.ContainsKey( path ) ) is { } unknown )
        {
            throw new BookOperationRefusedException( ErrorText.Format( PreparationText.AutomationStageScopeIsNoDocument, stage.Name, unknown ) );
        }

        // The stage reads the documents as the stages before it left them, in the order of the book.
        TransformSource[] sources = [ .. documents
            .Where( document => stage.Scope.IsEmpty || stage.Scope.Contains( document.Path ) )
            .Select( AsItStands ) ];
        switch ( stage.Kind )
        {
            case AutomationStageKind.Css:
                var styles = CssTransformPipeline.Run( stage.CssRules!, sources, resources, null, ct );
                var ( css, cssAccepted ) = AutomationChanges.Select( number,
                    [ .. styles.Findings.Select( finding => ( finding.Number, finding.RuleId, finding.Path, $"{finding.Element} {finding.Property}: {finding.Before}",
                        $"{finding.ResultProperty}: {finding.After}", finding.DependsOn ) ) ],
                    styles.Findings.Select( finding => finding.Number ),
                    rejected );
                return ( styles.Findings.Length, css.LeftOut.IsEmpty ? styles.AcceptAll( ct ) : styles.Accept( cssAccepted, ct ), css );
            case AutomationStageKind.Html:
                if ( !stage.Scope.IsEmpty && sources.FirstOrDefault( source => source.IsNavigationDocument ) is { } navigation )
                {
                    throw new BookOperationRefusedException( ErrorText.Format( PreparationText.HtmlTransformNavigationDocumentReadOnly, navigation.Path ) );
                }

                // Documents outside the stage's scope and the book's NCX still point into the documents it changes (#586).
                TransformSource[] references = [ .. documents
                    .Where( document => sources.All( source => source.Path != document.Path ) )
                    .Select( AsItStands ),
                    .. HtmlTransformPipeline.NavigationSources( resources, manifestNcxPath ) ];
                var elements = HtmlTransformPipeline.Run( stage.HtmlRules!, sources, references, null, ct );
                var ( html, htmlAccepted ) = AutomationChanges.Select( number,
                    [ .. elements.Findings.Select( finding => ( finding.Number, finding.RuleId, finding.Path, finding.Before, finding.After, finding.DependsOn ) ) ],
                    elements.Acceptable,
                    rejected );
                return ( elements.Findings.Length, html.LeftOut.IsEmpty ? elements.AcceptAll( ct ) : elements.Accept( htmlAccepted, ct ), html );
            case AutomationStageKind.Move:
                // A move that a document refuses stops the plan there, naming the stage and the document (#601, #598).
                var moves = HtmlMovePipeline.Run( stage.MoveRule!, sources, null, ct );
                if ( moves.Findings.FirstOrDefault( finding => finding.Refusal != HtmlMoveRefusal.None ) is { } refused )
                {
                    throw new BookOperationRefusedException( ErrorText.Format( PreparationText.AutomationMoveStageRefused, stage.Name, refused.Path ) );
                }

                // A move stage is chosen as a whole; its moves are not listed one by one.
                return ( moves.Findings.Sum( finding => finding.Moved.Length ), moves.Changes, AutomationStageChanges.None );
            case AutomationStageKind.Text:
                var text = TransformPipeline.Run( stage.TextRules!, sources, null, ct );
                var ( texts, textAccepted ) = AutomationChanges.Select( number,
                    [ .. text.Findings.Select( finding => ( finding.Number, finding.RuleId, finding.Path, finding.Before, finding.After, finding.DependsOn ) ) ],
                    text.Findings.Select( finding => finding.Number ),
                    rejected );
                return ( text.Findings.Length, texts.LeftOut.IsEmpty ? text.AcceptAll( ct ) : text.Accept( textAccepted, ct ), texts );
            default:
                throw new UnreachableException();
        }

        TransformSource AsItStands( TransformSource document ) => document with
        {
            Source = current[ document.Path ]
        };
    }
}
