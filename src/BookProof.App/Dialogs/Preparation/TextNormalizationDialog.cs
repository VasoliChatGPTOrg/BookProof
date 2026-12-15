namespace Vipl.BookProof.App.Dialogs.Preparation;

/// <summary>What the text normalization review starts from: the normalization the print profile suggests and the preview.</summary>
/// <param name="Preview">Runs a normalization over copies of the Revision and changes nothing; it is refused with the reason when it cannot run.</param>
internal sealed record TextNormalizationRequest( TextNormalizationOptions Options,
    Func<TextNormalizationOptions, CancellationToken, Task<PreparationPreview<TextNormalizationOptions, TextNormalizationFinding>>> Preview );

/// <summary>
/// Reviews one text normalization of the whole Revision (#451): Serbian Latin to Cyrillic or back, smart or plain
/// punctuation, or opt-in lossy ASCII spelling. Each change shows its text before and after with its warning, the places
/// left as written are listed with their reasons, and only the accepted changes are applied.
/// </summary>
internal sealed class TextNormalizationDialog : PreparationReviewDialog<TextNormalizationOptions, TextNormalizationFinding>
{
    private readonly ComboBox _kind;
    private readonly CheckBox _unspecified;
    private readonly TextBlock _kindHelp = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Classes = { StudioClasses.Muted }
    };

    internal TextNormalizationDialog( TextNormalizationRequest request )
        : base( request.Preview )
    {
        _kind = Forms.ChoiceField( "NormalizationKind",
            [ .. Enum.GetValues<TextNormalizationKind>().Select( kind => new DialogOption<TextNormalizationKind>( kind, KindCaption( kind ) ) ) ],
            request.Options.Kind,
            UiText.NormalizationKind );
        _unspecified = Forms.Register( "NormalizationUnspecified", new CheckBox
        {
            Content = UiText.NormalizationUnspecified,
            IsChecked = request.Options.IncludeUnspecifiedLanguage
        }, UiText.NormalizationUnspecified );
        Forms.Register( "NormalizationKindHelp", _kindHelp );
        _kind.SelectionChanged += ( _, _ ) => KindChanged();
        _unspecified.IsCheckedChanged += ( _, _ ) => OptionsChanged();
        Compose( PrintSetupText.PrintCommandNormalizeText, UiText.NormalizationHelp, Labeled( UiText.NormalizationKind, _kind ), _kindHelp, _unspecified );
        KindChanged();
    }

    private TextNormalizationKind Kind => ( ( DialogOption<TextNormalizationKind> ) _kind.SelectedItem! ).Value;

    private static bool ConvertsScript( TextNormalizationKind kind ) => kind is TextNormalizationKind.LatinToCyrillic or TextNormalizationKind.CyrillicToLatin;

    /// <summary>Text without a language is an option of the script conversions only; the other normalizations read every text.</summary>
    protected override TextNormalizationOptions Options => new( Kind, ConvertsScript( Kind ) && _unspecified.IsChecked == true );

    protected override string ChangeKind( PreparationChange<TextNormalizationFinding> change ) => change.Finding.Description;

    protected override string ChangeDetail( PreparationChange<TextNormalizationFinding> change ) => change.Finding.Warning ?? UiText.NormalizationNoWarning;

    protected override string ChangeCaption( int number )
    {
        var caption = base.ChangeCaption( number );
        return Selection!.Preview.Changes[ number - 1 ].Finding.Warning is null ? caption : UiText.Format( UiText.NormalizationChangeWarned, caption );
    }

    private void KindChanged()
    {
        _unspecified.IsEnabled = ConvertsScript( Kind );
        _kindHelp.Text = KindHelp( Kind );
        OptionsChanged();
    }

    private static string KindCaption( TextNormalizationKind kind ) => kind switch
    {
        TextNormalizationKind.LatinToCyrillic => UiText.NormalizationLatinToCyrillic,
        TextNormalizationKind.CyrillicToLatin => UiText.NormalizationCyrillicToLatin,
        TextNormalizationKind.SmartPunctuation => UiText.NormalizationSmartPunctuation,
        TextNormalizationKind.PlainPunctuation => UiText.NormalizationPlainPunctuation,
        _ => UiText.NormalizationAsciiFolding
    };

    private static string KindHelp( TextNormalizationKind kind ) => kind switch
    {
        TextNormalizationKind.LatinToCyrillic or TextNormalizationKind.CyrillicToLatin => UiText.NormalizationScriptHelp,
        TextNormalizationKind.SmartPunctuation => UiText.NormalizationSmartHelp,
        TextNormalizationKind.PlainPunctuation => UiText.NormalizationPlainHelp,
        _ => UiText.NormalizationAsciiHelp
    };
}
