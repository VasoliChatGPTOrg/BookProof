using System.Diagnostics;
using System.Xml;
using System.Xml.XPath;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// The time and cancellation one evaluation of a structure selector may spend in one content document (#453 "safe bounded
/// XPath evaluator", #690). Every navigator move of the evaluation checks it, so a selector whose predicates count or
/// compare the whole document for each element stops with a localized refusal instead of holding the document, and a
/// cancelled preview or output stops inside the evaluation rather than after it.
/// </summary>
internal sealed class EvaluationBudget( string expression, string path, CancellationToken ct )
{
    private readonly long _deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency * StructureXPath.MaximumEvaluationMilliseconds / 1_000;

    internal void Check()
    {
        ct.ThrowIfCancellationRequested();
        if ( Stopwatch.GetTimestamp() > _deadline )
        {
            throw new InvalidDataException( ErrorText.Format( PreparationText.XPathEvaluationTimedOut, expression, path, StructureXPath.MaximumEvaluationMilliseconds ) );
        }
    }
}

/// <summary>
/// A navigator over a parsed content document that charges every move to an <see cref="EvaluationBudget"/>. Its clones
/// share the budget; <see cref="Inner"/> is the document's own navigator, which the selection hands back to its caller so
/// that describing a selected element after the evaluation is not charged.
/// </summary>
internal sealed class BoundedNavigator( XPathNavigator inner, EvaluationBudget budget ) : XPathNavigator, IXmlLineInfo
{
    internal XPathNavigator Inner => inner;

    public override XmlNameTable NameTable => inner.NameTable;

    public override string LocalName => inner.LocalName;

    public override string Name => inner.Name;

    public override string NamespaceURI => inner.NamespaceURI;

    public override string Prefix => inner.Prefix;

    public override string BaseURI => inner.BaseURI;

    public override bool IsEmptyElement => inner.IsEmptyElement;

    public override XPathNodeType NodeType => inner.NodeType;

    public override string Value => inner.Value;

    public override object? UnderlyingObject => inner.UnderlyingObject;

    public int LineNumber => ( ( IXmlLineInfo ) inner ).LineNumber;

    public int LinePosition => ( ( IXmlLineInfo ) inner ).LinePosition;

    public bool HasLineInfo() => inner is IXmlLineInfo located && located.HasLineInfo();

    public override XPathNavigator Clone() => new BoundedNavigator( inner.Clone(), budget );

    public override bool IsSamePosition( XPathNavigator other ) => inner.IsSamePosition( Unwrapped( other ) );

    public override XmlNodeOrder ComparePosition( XPathNavigator? nav ) => inner.ComparePosition( nav is null ? null : Unwrapped( nav ) );

    public override bool IsDescendant( XPathNavigator? nav ) => nav is not null && inner.IsDescendant( Unwrapped( nav ) );

    public override bool MoveTo( XPathNavigator other ) => Charged( inner.MoveTo( Unwrapped( other ) ) );

    public override bool MoveToId( string id ) => Charged( inner.MoveToId( id ) );

    public override bool MoveToFirstAttribute() => Charged( inner.MoveToFirstAttribute() );

    public override bool MoveToNextAttribute() => Charged( inner.MoveToNextAttribute() );

    public override bool MoveToFirstNamespace( XPathNamespaceScope namespaceScope ) => Charged( inner.MoveToFirstNamespace( namespaceScope ) );

    public override bool MoveToNextNamespace( XPathNamespaceScope namespaceScope ) => Charged( inner.MoveToNextNamespace( namespaceScope ) );

    public override bool MoveToNext() => Charged( inner.MoveToNext() );

    public override bool MoveToPrevious() => Charged( inner.MoveToPrevious() );

    public override bool MoveToFirstChild() => Charged( inner.MoveToFirstChild() );

    public override bool MoveToParent() => Charged( inner.MoveToParent() );

    public override void MoveToRoot()
    {
        budget.Check();
        inner.MoveToRoot();
    }

    private bool Charged( bool moved )
    {
        budget.Check();
        return moved;
    }

    private static XPathNavigator Unwrapped( XPathNavigator navigator ) => navigator is BoundedNavigator bounded ? bounded.Inner : navigator;
}
