using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs.Typography;

internal sealed record TypographyDialogRequest( string Source, int Anchor, int Active, string? Language, TypographyOptions Options );

internal sealed partial class TypographyDialog : StudioDialog, IDisposable
{
    private readonly TypographyDialogRequest _request;
    private readonly ComboBox _scope, _quotes;
    private readonly TextBox _language, _words, _substitutions;
    private readonly CheckBox _smart, _bind, _normalize, _remove;
    private readonly ListBox _changes = new()
    {
        Classes = { StudioClasses.TypographyChanges }
    };
    private readonly TextBlock _summary = new()
    {
        TextWrapping = TextWrapping.Wrap
    };
    private readonly TextBlock _error = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Classes = { StudioClasses.FileError }
    };
    private readonly Button _apply = new()
    {
        Content = FormattingText.ApplyTypographyCorrections,
        IsDefault = true,
        IsEnabled = false,
        Classes = { StudioClasses.Primary }
    };
    private readonly LatestOperation _work = new();
    private TypographyPreview? _result;

    internal Task PreviewTask { get; private set; } = Task.CompletedTask;

    internal TypographyDialog( TypographyDialogRequest request )
    {
        _request = request;
        Classes.Add( StudioClasses.TypographyDialog );
        Title = FormattingText.TypographyCorrections;
        var options = request.Options;
        _scope = ChoiceField( "TypographyScope",
            [
                new( TypographyScope.Selection, FormattingText.SelectedText ),
                new( TypographyScope.CurrentHtml, UiText.CurrentHtml )
            ],
            request.Anchor == request.Active ? TypographyScope.CurrentHtml : options.Scope,
            FormattingText.TypographyScope );
        _quotes = ChoiceField( "TypographyQuotes",
            [
                new( QuoteConvention.LanguageDefault, FormattingText.QuotesFromLanguage ),
                new( QuoteConvention.English, FormattingText.EnglishQuotes ),
                new( QuoteConvention.LowHigh, FormattingText.LowHighQuotes ),
                new( QuoteConvention.Guillemets, FormattingText.GuillemetQuotes )
            ],
            options.Quotes,
            FormattingText.QuoteConvention );
        _language = TextField( "TypographyLanguage", options.Language.Length > 0 ? options.Language : request.Language ?? "", FormattingText.TypographyLanguage );
        _words = TextField( "TypographyWords", string.Join( ", ", options.NonbreakingWords ), FormattingText.NonbreakingWords );
        var substitutionLines = options.Substitutions.Select( rule => rule.From + " " + SourceTypography.SubstitutionSeparator + " " + rule.To );
        _substitutions = TextField( "TypographySubstitutions", string.Join( Environment.NewLine, substitutionLines ), FormattingText.OcrSubstitutions );
        _substitutions.AcceptsReturn = true;
        _substitutions.Classes.Add( StudioClasses.TypographyRules );
        _smart = Toggle( "TypographySmartQuotes", FormattingText.ReplaceStraightQuotes, options.SmartQuotes );
        _bind = Toggle( "TypographyBindWords", FormattingText.BindNonbreakingWords, options.BindWords );
        _normalize = Toggle( "TypographyNormalize", FormattingText.NormalizeDiacritics, options.NormalizeDiacritics );
        _remove = Toggle( "TypographyRemoveSoftHyphens", FormattingText.RemoveSoftHyphens, options.RemoveSoftHyphens );
        Register( "TypographyChanges", _changes, FormattingText.TypographyPreview );
        Register( "TypographyError", _error );
        Register( "TypographyApply", _apply );
        _apply.Click += ( _, _ ) => Close( _result );
        Content = ScrollingForm( [ DialogTitle( FormattingText.TypographyCorrections ), WrappedText( FormattingText.TypographyCorrectionsHelp ) ], _apply, BuildFields() );
        ObserveOptions();
    }

    private CheckBox Toggle( string name, string label, bool value ) => Register( name, new CheckBox
    {
        Content = label,
        IsChecked = value
    }, label );

    private StackPanel BuildFields()
    {
        var preview = Register( "TypographyPreview", new Button
        {
            Content = FormattingText.PreviewTypographyCorrections
        } );
        preview.Click += ( _, _ ) => Events.Start( () => PreviewTask = PreviewAsync() );
        return FormFields( Pair( FormattingText.TypographyScope, _scope, FormattingText.TypographyLanguage, _language ),
            Row( _smart, _quotes ),
            _bind,
            WrappedText( FormattingText.NonbreakingWords ),
            _words,
            Row( _normalize, _remove ),
            WrappedText( FormattingText.OcrSubstitutionHelp ),
            _substitutions,
            Row( preview, _summary ),
            _changes,
            _error );
    }

    public void Dispose() => _work.Dispose();
}
