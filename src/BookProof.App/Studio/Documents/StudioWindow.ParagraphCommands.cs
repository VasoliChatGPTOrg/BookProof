using AngleSharp.Dom;
using Avalonia.Automation;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly ComboBox _paragraphTagChoice = new()
    {
        Classes = { StudioClasses.Choice },
        ItemsSource = HtmlGrammar.StyleBlocks,
        IsEnabled = false
    };

    private readonly TextBlock _paragraphLanguageControl = Text( StudioControls.NoValue );
    private readonly SuppressionScope _showingParagraphTag = new();

    private IEnumerable<Control> AlignmentControls => ParagraphPropertyWorkflows.AlignmentIds.SelectMany( id => Commands.GetValueOrDefault( id ) ?? [] );

    private void RegisterParagraphCommands() => ParagraphWorkflows.Register( _commandRouter, CanApplyNamedStyle );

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
                    await ExecuteAsync( ParagraphPropertyWorkflows.TagPrefix + tag );
                    UpdateStyleInspector();
                } ) );
            }
        };
        return Named( "StudioParagraphTagChoice", _paragraphTagChoice );
    }

    /// <summary>The Inspector's language of the inspected element, with the command that changes it.</summary>
    private StackPanel ParagraphLanguageField() => Row( Named( "StudioParagraphLanguage", _paragraphLanguageControl ), Cmd( "element-language", FormattingText.ChangeLanguage, "typography" ) );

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
