namespace Vipl.BookProof.Markup;

/// <summary>Case-sensitive MathML names shared by source completion and print normalization.</summary>
public static class MathMlNames
{
    public const string Root = "math";
    public const string Row = "mrow";
    public const string Operator = "mo";
    public const string Fraction = "mfrac";
    public const string Table = "mtable";
    public const string TableRow = "mtr";
    public const string Cell = "mtd";
    public const string Fenced = "mfenced";
    public const string LabeledRow = "mlabeledtr";
    public const string Annotation = "annotation";
    public const string AnnotationXml = "annotation-xml";
    public const string ColumnSpan = "columnspan";
    public const string Side = "side";
    public const string Left = "left";
    public const string Separators = "separators";
    public const string Separator = "separator";
    public const string Open = "open";
    public const string Close = "close";
    public const string Fence = "fence";
    public const string Form = "form";
    public const string Prefix = "prefix";
    public const string Infix = "infix";
    public const string Postfix = "postfix";

    /// <summary>Common layout elements. Completion supplies its attribute rules separately, and print adds its legacy elements.</summary>
    public static ImmutableArray<string> Layout { get; } =
    [
        Row,
        "mi",
        "mn",
        "mtext",
        "mspace",
        "ms",
        "msqrt",
        "mroot",
        "mstyle",
        "merror",
        "mpadded",
        "mphantom",
        "msub",
        "msup",
        "msubsup",
        "munder",
        "mover",
        "munderover",
        "mmultiscripts",
        "mprescripts",
        TableRow,
        "semantics"
    ];
}
