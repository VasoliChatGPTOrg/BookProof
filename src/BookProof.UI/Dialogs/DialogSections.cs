using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.UI.Dialogs;

/// <summary>
/// The heading and the body of a dialog above its actions (#573). The body takes the room that the heading leaves, and a list or a preview in it
/// scrolls by itself. On a small screen the heading can leave too little. Heading and body then scroll together, and the body keeps a usable height.
/// </summary>
public sealed partial class DialogSections : OverflowScroll
{
    private readonly Sections _sections;

    /// <summary>The least height of a body that fills whatever height it gets, from the layout metrics.</summary>
    [ StyledProperty ]
    public partial double BodyMinHeight { get; set; }

    public DialogSections( Control heading, Control body )
    {
        Content = _sections = new( heading, body );
        // Another page of a body with tabs can need another height.
        body.AddHandler( SelectingItemsControl.SelectionChangedEvent, ( _, changed ) =>
        {
            if ( changed.Source is TabControl )
            {
                _sections.InvalidateMeasure();
            }
        } );
        Bind( BodyMinHeightProperty, this.GetResourceObservable( "Studio.Layout.Dialog.BodyMinHeight" ) );
    }

    protected override Size MeasureOverride( Size availableSize )
    {
        ( _sections.Room, _sections.BodyMinHeight ) = ( availableSize.Height, BodyMinHeight );
        return base.MeasureOverride( availableSize );
    }

    private sealed class Sections : Panel
    {
        private readonly Control _heading;
        private readonly Control _body;

        /// <summary>The height that the dialog has for both sections.</summary>
        internal double Room
        {
            get;
            set
            {
                if ( LayoutValue.Unchanged( field, value ) )
                    return;
                field = value;
                InvalidateMeasure();
            }
        }

        internal double BodyMinHeight { get; set; }

        internal Sections( Control heading, Control body )
        {
            _heading = heading;
            _body = body;
            Children.AddRange( [ heading, body ] );
        }

        protected override Size MeasureOverride( Size availableSize )
        {
            _heading.Measure( new( availableSize.Width, double.PositiveInfinity ) );
            var rest = Math.Max( 0, Room - _heading.DesiredSize.Height );
            _body.Measure( new( availableSize.Width, rest ) );
            // Panes that know their height are short as soon as it does not fit. A list takes any height, so a metric or the content of the body says
            // when it is too short.
            var content = ( _body as Decorator )?.Child;
            var shown = content is TabControl { SelectedContent: Control page } ? page : content;
            var own = ( shown as DialogPanes ?? ( shown as Panel )?.Children.OfType<DialogPanes>().FirstOrDefault() )?.HasOwnHeight( availableSize.Width ) == true;
            var usable = Math.Max( BodyMinHeight, content?.MinHeight ?? 0 );
            if ( !own && rest >= usable )
                return Total();
            // Such a body gets the height that it asks for, a list no more than the whole room.
            _body.Measure( new( availableSize.Width, own ? double.PositiveInfinity : Math.Max( Room, usable ) ) );
            rest = Math.Max( rest, _body.DesiredSize.Height );
            _body.Measure( new( availableSize.Width, rest ) );
            return Total();

            Size Total() => new( Math.Max( _heading.DesiredSize.Width, _body.DesiredSize.Width ), _heading.DesiredSize.Height + _body.DesiredSize.Height );
        }

        protected override Size ArrangeOverride( Size finalSize )
        {
            var top = _heading.DesiredSize.Height;
            _heading.Arrange( new( 0, 0, finalSize.Width, top ) );
            _body.Arrange( new( 0, top, finalSize.Width, Math.Max( 0, finalSize.Height - top ) ) );
            return finalSize;
        }
    }
}
