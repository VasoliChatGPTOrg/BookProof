using System.Collections.Immutable;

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

    /// <summary>A row of commands that show their picture only.</summary>
    public RibbonRow Icons( params ImmutableArray<( string Id, string Caption, string Icon )> commands ) =>
        new( [ .. commands.Select( command => Icon( command.Id, command.Caption, command.Icon ) ) ] );

    /// <summary>A button whose main action is the first choice of its menu, so both places give the action one name.</summary>
    public RibbonSplitButton Split( string caption, string icon, params ImmutableArray<( string Caption, string Id )> choices ) =>
        new( choices[ 0 ].Id, text( caption ), icon, Labeled( choices ) )
        {
            Name = text( choices[ 0 ].Caption )
        };

    /// <summary>A menu that shows its picture only; its caption is the tip.</summary>
    public RibbonChoiceMenu Menu( string caption, string icon, params ImmutableArray<( string Caption, string Id )> choices ) =>
        new( text( caption ), icon, Labeled( choices ) )
        {
            ShowLabel = false
        };

    private ImmutableArray<( string Label, string Id )> Labeled( ImmutableArray<( string Caption, string Id )> choices ) =>
        [ .. choices.Select( choice => ( text( choice.Caption ), choice.Id ) ) ];
}
