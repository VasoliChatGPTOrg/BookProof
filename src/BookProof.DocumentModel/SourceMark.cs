namespace Vipl.BookProof.DocumentModel;

/// <summary>
/// A short label that a module asks the Code and Design views to draw at a place of a document's source (#686 "inline Design/Code
/// markers"). The views draw it beside the text and never change the text, its layout or the selection for it. <see cref="Uncertain"/>
/// marks a label its owner cannot vouch for; it is drawn differently, not hidden.
/// </summary>
public readonly record struct SourceMark( int Offset, string Label, bool Uncertain )
{
    /// <summary>Written after an uncertain label wherever it is drawn.</summary>
    public const string UncertainSuffix = "?";

    /// <summary>Written between the labels that share one line or one place.</summary>
    public const string Separator = " · ";

    /// <summary>The label as drawn.</summary>
    public string Text => Uncertain ? Label + UncertainSuffix : Label;
}
