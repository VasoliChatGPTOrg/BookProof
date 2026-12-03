namespace Vipl.BookProof.App.Dialogs.Typography;

internal sealed record TypographyDialogRequest( string Source, int Anchor, int Active, string? Language, TypographyOptions Options );

internal sealed partial class TypographyDialog : StudioDialog
{
    private readonly TypographyDialogRequest _request;
    private readonly ComboBox _scope, _quotes;
    private readonly TextBox _language, _words, _substitutions;
    private readonly CheckBox _smart, _bind, _normalize, _remove;
    private readonly ListBox _changes = new()
    {
        Classes = { "studio-typography-changes" }
    };
    private readonly TextBlock _summary = new()
    {
        TextWrapping = TextWrapping.Wrap
    };
    private readonly TextBlock _error = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Classes = { "studio-file-error" }
    };
    private readonly Button _apply = new()
    {
        Content = UiText.ApplyTypographyCorrections,
        IsDefault = true,
        IsEnabled = false,
        Classes = { "studio-primary" }
    };
    private readonly LatestOperation _work = new();
    private TypographyPreview? _result;

    internal Task PreviewTask { get; private set; } = Task.CompletedTask;

    internal TypographyDialog( TypographyDialogRequest request )
    {
        _request = request;
        Classes.Add( "studio-typography-dialog" );
        Title = UiText.TypographyCorrections;
        var options = request.Options;
        _scope = ChoiceField( "TypographyScope",
            new DialogOption<TypographyScope>[]
        {
            new( TypographyScope.Selection, UiText.SelectedText ),
            new( TypographyScope.CurrentHtml, UiText.CurrentHtml )
        },
            request.Anchor == request.Active ? TypographyScope.CurrentHtml : options.Scope,
            UiText.TypographyScope );
        _quotes = ChoiceField( "TypographyQuotes",
            new DialogOption<QuoteConvention>[]
        {
            new( QuoteConvention.LanguageDefault, UiText.QuotesFromLanguage ),
            new( QuoteConvention.English, UiText.EnglishQuotes ),
            new( QuoteConvention.LowHigh, UiText.LowHighQuotes ),
            new( QuoteConvention.Guillemets, UiText.GuillemetQuotes )
        },
            options.Quotes,
            UiText.QuoteConvention );
        _language = TextField( "TypographyLanguage", options.Language.Length > 0 ? options.Language : request.Language ?? "", UiText.TypographyLanguage );
        _words = TextField( "TypographyWords", string.Join( ", ", options.NonbreakingWords ), UiText.NonbreakingWords );
        var substitutionLines = options.Substitutions.Select( rule => rule.From + " " + SourceTypography.SubstitutionSeparator + " " + rule.To );
        _substitutions = TextField( "TypographySubstitutions", string.Join( Environment.NewLine, substitutionLines ), UiText.OcrSubstitutions );
        _substitutions.AcceptsReturn = true;
        _substitutions.Classes.Add( "studio-typography-rules" );
        _smart = Toggle( "TypographySmartQuotes", UiText.ReplaceStraightQuotes, options.SmartQuotes );
        _bind = Toggle( "TypographyBindWords", UiText.BindNonbreakingWords, options.BindWords );
        _normalize = Toggle( "TypographyNormalize", UiText.NormalizeDiacritics, options.NormalizeDiacritics );
        _remove = Toggle( "TypographyRemoveSoftHyphens", UiText.RemoveSoftHyphens, options.RemoveSoftHyphens );
        Register( "TypographyChanges", _changes, UiText.TypographyPreview );
        Register( "TypographyError", _error );
        Register( "TypographyApply", _apply );
        _apply.Click += ( _, _ ) => Close( _result );
        Content = new ScrollViewer
        {
            Content = BuildContent()
        };
        ObserveOptions();
        Closed += ( _, _ ) => _work.Dispose();
    }

    private CheckBox Toggle( string name, string label, bool value ) => Register( name, new CheckBox
    {
        Content = label,
        IsChecked = value
    }, label );

    private Control BuildContent()
    {
        var preview = Register( "TypographyPreview", new Button
        {
            Content = UiText.PreviewTypographyCorrections
        } );
        preview.Click += async ( _, _ ) =>
        {
            PreviewTask = PreviewAsync();
            await PreviewTask;
        };
        return new StackPanel
        {
            Classes = { "studio-dialog-panel", "studio-dialog-panel-loose" },
            Children =
            {
                DialogTitle( UiText.TypographyCorrections ),
                WrappedText( UiText.TypographyCorrectionsHelp ),
                Pair( UiText.TypographyScope, _scope, UiText.TypographyLanguage, _language ),
                StudioControls.Row( _smart, _quotes ),
                _bind,
                WrappedText( UiText.NonbreakingWords ),
                _words,
                StudioControls.Row( _normalize, _remove ),
                WrappedText( UiText.OcrSubstitutionHelp ),
                _substitutions,
                StudioControls.Row( preview, _summary ),
                _changes,
                _error,
                StudioControls.Row( CancelButton(), _apply )
            }
        };
    }
}
