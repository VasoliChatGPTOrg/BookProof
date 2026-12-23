using Vipl.BookProof.Lexicon.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Shell.Routing;
using Vipl.BookProof.Typography;

namespace Vipl.BookProof.Lexicon;

/// <summary>Shows the word at a place of the book in the dictionaries of its language, beside the word and without leaving the text (#440).</summary>
public sealed class DictionaryPopupCommand( DictionaryLookupCommand lookup, DictionaryReading reading ) : ITextClickCommand
{
    public const string CommandId = "dictionary-popup";

    public string Id => CommandId;

    public ContentCommandScope Scope => ContentCommandScope.All;

    /// <summary>Without an imported dictionary a click has nothing to show and keeps its ordinary meaning.</summary>
    public bool AnswersClicks => reading.OnClick && !lookup.Library.Sources.IsEmpty;

    public string ClickHelp => DictionaryUiText.DictionaryClickHelp;

    /// <summary>The reader asked for the dictionary, so it opens ready for typing, also beside no word.</summary>
    public Task ExecuteAsync( ContentCommandInvocation invocation ) => ShowAsync( invocation, true );

    /// <summary>A click beside every word shows nothing.</summary>
    public Task AnswerClickAsync( ContentCommandInvocation invocation ) => ShowAsync( invocation, false );

    private async Task ShowAsync( ContentCommandInvocation invocation, bool takesFocus )
    {
        if ( invocation.Host is not IAnchoredContentCommandHost host )
        {
            // An explicit lookup can open the ordinary dialog. A reading click must never take the focus.
            if ( takesFocus )
            {
                await lookup.ExecuteAsync( invocation );
            }
            return;
        }

        var ( word, language ) = await DictionaryLookup.ReadPlaceAsync( invocation.Source, invocation.Anchor, invocation.Active, TypographyText.LanguageAt, invocation.Cancellation );
        if ( word is null && !takesFocus )
            return;
        var dictionaries = await lookup.Library.LoadAsync( invocation.Cancellation );
        if ( !invocation.SourceIsCurrent() )
            return;
        ( int Start, int End )? written = word is { } found ? ( found.Start, found.End ) : null;
        ( int Start, int End )? selected = invocation.Anchor == invocation.Active ? null
            : ( Math.Min( invocation.Anchor, invocation.Active ), Math.Max( invocation.Anchor, invocation.Active ) );
        DictionaryPopupRequest request = new( word?.Word ?? "", reading.Language ?? language, dictionaries, selected ?? written, takesFocus );
        // The popup stands at the word it shows. A mark or a note is for all the text the reader selected.
        host.ShowBeside( new DictionaryPopupView( request, host, invocation.PublishStatus ), written ?? ( invocation.Active, invocation.Active ) );
    }
}
