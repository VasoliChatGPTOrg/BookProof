using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Markup;

namespace Vipl.BookProof.RichContent;

/// <summary>Mixed selections show indeterminate toggles. Only a range of list items supports nesting.</summary>
public readonly record struct ListSelectionState( bool? Bulleted, bool? Numbered, bool ItemsOnly )
{
    public static ListSelectionState Empty => new( false, false, false );

    public static ListSelectionState Read( DesignDocument document, DocumentSelection selection )
    {
        var blocks = document.Blocks;
        if ( selection.Anchor.BlockIndex is not { } anchor || selection.Active.BlockIndex is not { } active ||
            selection.Anchor.Side != selection.Active.Side || selection.Anchor.Path != selection.Active.Path )
            return Empty;
        var start = Math.Min( anchor, active );
        var end = Math.Max( anchor, active );
        if ( end >= blocks.Count || start < 0 )
            return Empty;
        // A range ending at the start of the next block excludes it, in either direction.
        if ( start != end && ( selection.Direction == SelectionDirection.Backward ? selection.Anchor : selection.Active ).TextOffset == 0 )
        {
            end --;
        }
        var bulleted = false;
        var numbered = false;
        var plain = false;
        for ( var index = start; index <= end; index ++ )
        {
            var parent = blocks[ index ].ParentElement;
            while ( parent is not null && parent is not { NamespaceUri: XmlNamespaces.Xhtml, LocalName: HtmlTags.OrderedList or HtmlTags.UnorderedList } )
            {
                parent = parent.ParentElement;
            }
            bulleted |= parent?.LocalName == HtmlTags.UnorderedList;
            numbered |= parent?.LocalName == HtmlTags.OrderedList;
            plain |= parent is null;
        }
        return new( StateOf( bulleted, numbered ), StateOf( numbered, bulleted ), !plain );

        bool? StateOf( bool found, bool other ) => found && ( other || plain ) ? null : found;
    }
}
