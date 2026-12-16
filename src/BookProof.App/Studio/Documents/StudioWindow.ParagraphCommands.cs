using AngleSharp.Dom;
using Avalonia.Automation;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string ParagraphTagPrefix = "paragraph-tag:";

    /// <summary>The alignment commands and the CSS alignment each gives the selected paragraphs.</summary>
    private static readonly ImmutableArray<( string Command, string Alignment )> AlignmentCommands = [ ( "align-left", "left" ), ( "align-center", "center" ), ( "align-right", "right" ), ( "justify", "justify" ) ];

    private readonly ComboBox _paragraphTagChoice = new()
    {
        Classes = { StudioClasses.Choice },
        ItemsSource = HtmlGrammar.StyleBlocks,
        IsEnabled = false
    };

    private readonly TextBlock _paragraphLanguageControl = Text( StudioControls.NoValue );
    private readonly SuppressionScope _showingParagraphTag = new();

    private IEnumerable<Control> AlignmentControls => AlignmentCommands.SelectMany( entry => Commands.GetValueOrDefault( entry.Command ) ?? [] );

    private void RegisterParagraphCommands()
    {
        _commandRouter.Register( ParagraphPropertyWorkflows.PropertiesCommand, ParagraphWorkflows.EditPropertiesAsync, ParagraphCommandUnavailable );
        _commandRouter.Register( [ .. AlignmentCommands.Select( entry => entry.Command ) ],
            command => ChangeParagraphsAsync( command, ( selection, indices ) => Session.AlignParagraphsAsync( selection, indices, AlignmentCommands.Single( entry => entry.Command == command ).Alignment ),
                FormattingText.ParagraphAlignmentApplied ),
            _ => ParagraphCommandUnavailable() );
        _commandRouter.RegisterPrefix( ParagraphTagPrefix,
            command => ChangeParagraphsAsync( command, ( selection, indices ) => Session.RetagParagraphsAsync( selection, indices, command[ ParagraphTagPrefix.Length .. ] ), FormattingText.ParagraphTagChanged ),
            ParagraphCommandUnavailable );
    }

    private string? ParagraphCommandUnavailable() => CanApplyNamedStyle() ? null : FormattingText.SelectAWritableRevisionParagraphFirst;

    /// <summary>The Inspector's semantic tag choice, which retags the selected paragraphs once its drop-down closes.</summary>
    private ComboBox ParagraphTagChoice()
    {
        AutomationProperties.SetName( _paragraphTagChoice, UiText.ChangeParagraphTag );
        _paragraphTagChoice.SelectionChanged += ( _, _ ) =>
        {
            if ( !_showingParagraphTag.Suppressed && _paragraphTagChoice.SelectedItem is string tag )
            {
                _paragraphTagChoice.AfterDropDownCloses( () => Events.Start( async () =>
                {
                    await ExecuteAsync( ParagraphTagPrefix + tag );
                    UpdateStyleInspector();
                } ) );
            }
        };
        return Named( "StudioParagraphTagChoice", _paragraphTagChoice );
    }

    /// <summary>The Inspector's language of the inspected element, with the command that changes it.</summary>
    private StackPanel ParagraphLanguageField() => Row( Named( "StudioParagraphLanguage", _paragraphLanguageControl ), Cmd( "element-language", FormattingText.ChangeLanguage, "typography" ) );

    /// <summary>
    /// Applies a paragraph change to the paragraphs the selection covers, or the inspected one, as one undoable transaction, and
    /// keeps the paragraph selection on the changed revision of its document.
    /// </summary>
    private async Task ChangeParagraphsAsync( string command, Func<ParagraphSelection, ImmutableArray<int>, Task> change, string status )
    {
        if ( CommandRefused( command ) )
            return;
        var selection = StyleSelection!;
        var buffer = Session.Open( selection.Side, selection.Path );
        var indices = Linked.SourceLocationModel( buffer ).SelectedBlockIndices( State.ViewFor( selection.Side, selection.Path ).Selection, selection.Index );
        try
        {
            await change( selection, indices );
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, ControlsText.Paragraph, FormattingText.ParagraphChangeCouldNotBeApplied );
            return;
        }

        StyleSelection = selection with
        {
            Revision = Session.Open( selection.Side, selection.Path ).Revision
        };
        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = status;
    }

    /// <summary>Shows the paragraph's tag in the tag choice and the inspected element's language, which it inherits when it has none.</summary>
    private void ShowParagraphIdentity( IElement? paragraph, IElement? inspected, bool editable )
    {
        using ( _showingParagraphTag.Enter() )
        {
            _paragraphTagChoice.SelectedItem = paragraph?.LocalName is { } tag && HtmlGrammar.StyleBlocks.Contains( tag ) ? tag : null;
            _paragraphTagChoice.IsEnabled = editable;
            _homeBlock.SelectedItem = _paragraphTagChoice.SelectedItem;
            _homeBlock.IsEnabled = editable;
        }
        _paragraphLanguageControl.Text = EffectiveLanguage( inspected ) ?? StudioControls.NoValue;
    }

    private void ClearParagraphIdentity() => ShowParagraphIdentity( null, null, false );

    private static string? EffectiveLanguage( IElement? element ) => element is null ? null : new[] { element }
        .Concat( element.Ancestors<IElement>() )
        .Select( candidate => candidate.GetAttribute( MarkupAttributes.Lang ) ?? candidate.GetAttribute( MarkupAttributes.XmlLang ) )
        .FirstOrDefault( language => language is not null );
}
