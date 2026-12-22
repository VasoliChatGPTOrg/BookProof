namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private DesignTypingHost TypingHost => field ??= new( this );

    private DesignRangeController DesignRanges => field ??= new( TypingHost, Views, Events );

    private sealed class DesignTypingHost( StudioWindow window ) : FeatureHost( window ), IDesignRangeHost, IDesignTypingHost
    {
        private DesignTyping Typing => field ??= new( this );

        public SuppressionScope Restoring => Window._restoringLocations;

        public bool UsesCode => Selections.UsesCode;

        public void SelectParagraph( SourceBuffer buffer, int index ) => Window.SelectParagraph( buffer, index, preserveSelection: true );

        public void ResumeParagraph( SourceBuffer buffer ) => Window.DesignRanges.ResumeParagraph( buffer );

        public Task BreakAsync( bool soft ) => Typing.BreakAsync( soft );

        public Task MergeAsync( int opening, bool backward ) => Typing.MergeAsync( opening, backward );

        public Task BreakRangeAsync( bool soft ) => Typing.BreakRangeAsync( soft );

        public Task ReplaceRangeAsync( string value ) => Typing.ReplaceRangeAsync( value );
    }
}
