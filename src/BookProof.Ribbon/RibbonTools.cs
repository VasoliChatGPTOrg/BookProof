using System.Collections.Immutable;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Ribbon;

/// <summary>Bind the shared ribbon's compact command descriptions to the current language when a group is created.</summary>
internal sealed class RibbonTools( Func<string, string> text )
{
    internal RibbonGroupContent Group( string caption, int priority, params ImmutableArray<RibbonItem> items ) =>
        new( text( caption ), priority, items );

    internal RibbonColumn Pair( ( string Id, string Caption, string Icon ) top, ( string Id, string Caption, string Icon ) bottom ) =>
        new( Small( top.Id, top.Caption, top.Icon ), Small( bottom.Id, bottom.Caption, bottom.Icon ) );

    internal RibbonButton Small( string id, string caption, string icon ) => new( id, text( caption ), icon, RibbonCommandSize.Small );

    internal RibbonButton Large( string id, string caption, string icon ) => new( id, text( caption ), icon, RibbonCommandSize.Large );

    internal RibbonButton Icon( string id, string caption, string icon ) => new( id, text( caption ), icon, RibbonCommandSize.Icon );
}
