namespace Vipl.BookProof.Preparation;

/// <summary>The kind of rules a stage of an automation plan runs.</summary>
public enum AutomationStageKind
{
    Text, Css, Html,

    /// <summary>A move of elements within each document (#601), as a structural stage of a plan (#598).</summary>
    Move
}

/// <summary>
/// One stage of an automation plan (#469): a named set of rules of one kind, whether it runs, and the content documents
/// it is limited to by book path; an empty scope means every content document.
/// </summary>
public sealed record AutomationStage
{
    private AutomationStage( string name, AutomationStageKind kind )
    {
        Name = name;
        Kind = kind;
    }

    public string Name { get; }

    public AutomationStageKind Kind { get; }

    public bool Enabled { get; init; } = true;

    public ImmutableArray<string> Scope { get; init; } = [];

    /// <summary>The rules of a <see cref="AutomationStageKind.Text"/> stage.</summary>
    public TransformRuleSet? TextRules { get; private init; }

    /// <summary>The rules of a <see cref="AutomationStageKind.Css"/> stage.</summary>
    public CssTransformRuleSet? CssRules { get; private init; }

    /// <summary>The move of a <see cref="AutomationStageKind.Move"/> stage.</summary>
    public HtmlMoveRule? MoveRule { get; private init; }

    /// <summary>The rules of a <see cref="AutomationStageKind.Html"/> stage.</summary>
    public HtmlTransformRuleSet? HtmlRules { get; private init; }

    public static AutomationStage Of( string name, TransformRuleSet rules ) => new( name, AutomationStageKind.Text )
    {
        TextRules = rules ?? throw new ArgumentNullException( nameof( rules ) )
    };

    public static AutomationStage Of( string name, CssTransformRuleSet rules ) => new( name, AutomationStageKind.Css )
    {
        CssRules = rules ?? throw new ArgumentNullException( nameof( rules ) )
    };

    public static AutomationStage Of( string name, HtmlMoveRule move ) => new( name, AutomationStageKind.Move )
    {
        MoveRule = move ?? throw new ArgumentNullException( nameof( move ) )
    };

    public static AutomationStage Of( string name, HtmlTransformRuleSet rules ) => new( name, AutomationStageKind.Html )
    {
        HtmlRules = rules ?? throw new ArgumentNullException( nameof( rules ) )
    };
}

/// <summary>
/// An ordered list of stages (#469). Each stage that runs reads what the stages before it wrote. A plan is a value:
/// reordering, enabling or limiting a stage gives a new plan.
/// </summary>
public sealed record AutomationPlan( ImmutableArray<AutomationStage> Stages )
{
    /// <summary>The most stages a plan may hold.</summary>
    public const int MaximumStages = 64;

    /// <summary>The plan with the stage at <paramref name="from"/> standing at <paramref name="to"/>.</summary>
    public AutomationPlan Moved( int from, int to )
    {
        var stage = Stages[ from ];
        return new( Stages.RemoveAt( from ).Insert( to, stage ) );
    }

    /// <summary>The plan with the stage at <paramref name="index"/> replaced by what <paramref name="change"/> makes of it.</summary>
    public AutomationPlan With( int index, Func<AutomationStage, AutomationStage> change )
    {
        ArgumentNullException.ThrowIfNull( change );
        return new( Stages.SetItem( index, change( Stages[ index ] ) ) );
    }
}
