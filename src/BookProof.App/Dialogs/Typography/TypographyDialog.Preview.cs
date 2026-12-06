using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.App.Dialogs.Typography;

internal sealed partial class TypographyDialog
{
    private void ObserveOptions()
    {
        Control[] inputs = [ _scope, _quotes, _language, _words, _substitutions, _smart, _bind, _normalize, _remove ];
        foreach ( var input in inputs )
        {
            input.PropertyChanged += ( _, args ) =>
            {
                if ( args.Property == TextBox.TextProperty || args.Property == ToggleButton.IsCheckedProperty || args.Property == SelectingItemsControl.SelectedItemProperty )
                {
                    _work.Cancel();
                    _result = null;
                    _apply.IsEnabled = false;
                    _changes.ItemsSource = null;
                    _summary.Text = UiText.TypographyPreviewRequired;
                }
            };
        }
    }

    private TypographyOptions ReadOptions() => new()
    {
        Scope = ( ( DialogOption<TypographyScope> ) _scope.SelectedItem! ).Value,
        Language = _language.Text ?? "",
        Quotes = ( ( DialogOption<QuoteConvention> ) _quotes.SelectedItem! ).Value,
        SmartQuotes = _smart.IsChecked == true,
        BindWords = _bind.IsChecked == true,
        NonbreakingWords = [ .. ( _words.Text ?? "" ).Split( ',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries ) ],
        NormalizeDiacritics = _normalize.IsChecked == true,
        RemoveSoftHyphens = _remove.IsChecked == true,
        Substitutions = SourceTypography.ParseSubstitutions( _substitutions.Text ?? "" )
    };

    private Task PreviewAsync() => _work.RunAsync( async operation =>
    {
        _apply.IsEnabled = false;
        _error.Text = "";
        _summary.Text = UiText.PreparingTypographyPreview;
        try
        {
            var options = ReadOptions();
            var result = await Task.Run( () => SourceTypography.Preview( _request.Source, _request.Anchor, _request.Active, options, operation.Token ), operation.Token ).ConfigureAwait(false);
            if ( !operation.IsCurrent )
                return;
            _result = result;
            _changes.ItemsSource = result.Changes.Select( change => UiText.Format( UiText.TypographyChangeRow,
                Visible( change.Before ), Visible( change.After ), Visible( change.Context ) ) ).ToArray();
            _summary.Text = UiText.Format( UiText.TypographyPreviewCount, result.Changes.Length );
            _apply.IsEnabled = result.Before != result.After;
        }
        catch ( Exception error ) when ( error is InvalidDataException or System.Xml.XmlException )
        {
            if ( operation.IsCurrent )
            {
                _error.Text = UiText.Format( UiText.TypographyPreviewFailed, error.Message );
                _summary.Text = UiText.TypographyPreviewRequired;
            }
        }
    } );

    private static string Visible( string text ) => text
        .Replace( SourceCharacters.NonbreakingSpace.ToString(), UiText.NonbreakingSpaceMarker, StringComparison.Ordinal )
        .Replace( SourceCharacters.SoftHyphen.ToString(), UiText.SoftHyphenMarker, StringComparison.Ordinal );
}
