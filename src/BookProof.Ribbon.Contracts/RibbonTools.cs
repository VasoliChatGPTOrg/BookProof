using System.Collections.Immutable;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Ribbon;

/// <summary>Bind compact command descriptions to the current language when a group is created.</summary>
public sealed class RibbonTools( Func<string, string> text )
{
    public RibbonGroupContent Group( string caption, int priority, params ImmutableArray<RibbonItem> items ) =>
        new( text( caption ), priority, items );

    public RibbonColumn Pair( ( string Id, string Caption, string Icon ) top, ( string Id, string Caption, string Icon ) bottom ) =>
        new( Small( top.Id, top.Caption, top.Icon ), Small( bottom.Id, bottom.Caption, bottom.Icon ) );

    public RibbonButton Small( string id, string caption, string icon ) => new( id, text( caption ), icon, RibbonCommandSize.Small );

    public RibbonButton Large( string id, string caption, string icon ) => new( id, text( caption ), icon, RibbonCommandSize.Large );

    public RibbonButton Icon( string id, string caption, string icon, bool checkable = false ) =>
        new( id, text( caption ), icon, RibbonCommandSize.Icon, checkable );
}
