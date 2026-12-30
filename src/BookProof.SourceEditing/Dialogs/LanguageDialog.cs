using Avalonia.Layout;

namespace Vipl.BookProof.SourceEditing;

public sealed class LanguageDialog : DialogView
{
    private const string SerbianLatinTag = "sr-Latn";
    private const string SerbianCyrillicTag = "sr-Cyrl";

    private readonly ViewChoice<LanguageMode>[] _modes =
    [
        new( LanguageMode.Tag, SourceEditingText.LanguageTagMode ),
        new( LanguageMode.Inherit, SourceEditingText.InheritFromParent ),
        new( LanguageMode.Unknown, SourceEditingText.UnknownLanguageMode )
    ];

    private readonly bool _canSet;
    private readonly ComboBox _setting;
    private readonly TextBox _tag;
    private readonly TextBlock _summary, _error;

    public LanguageDialog( string path, SourceLanguageTarget target, bool canSet )
    {
        _canSet = canSet;
        Classes.Add( StudioClasses.LanguageDialog );
        Name = "StudioLanguageDialog";
        Title = target.Document ? SourceEditingText.CurrentHTMLDocumentLanguage : SourceEditingText.ElementLanguage;
        var current = target.Language ?? target.XmlLanguage;
        _setting = Forms.Register( "LanguageMode", new ComboBox
        {
            ItemsSource = _modes,
            SelectedItem = Mode( InitialMode( current ) ),
            HorizontalAlignment = HorizontalAlignment.Stretch
        }, SourceEditingText.LanguageSetting );
        _tag = Forms.Register( "LanguageTag", new TextBox
        {
            Text = current ?? "",
            PlaceholderText = SourceEditingText.SrLatnSrCyrlEnGB
        }, SourceEditingText.BCP47LanguageTag );
        _summary = Announced( new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.Muted }
        } );
        _error = Forms.Register( "LanguageError", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
            Classes = { StudioClasses.FileError }
        }, SourceEditingText.LanguageValidationError );
        _setting.SelectionChanged += ( _, _ ) => RefreshMode();
        _tag.WhenTextChanges( () => _error.IsVisible = false );
        RefreshMode();

        var apply = Forms.Register( "LanguageApply", new Button
        {
            Content = SourceEditingText.ApplyToTarget,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        }, SourceEditingText.ApplyLanguageToTarget );
        apply.Click += ( _, _ ) => Apply();
        var fields = new StackPanel
        {
            Classes = { StudioClasses.DialogFields }
        };
        fields.Children.AddRange( TargetDescription( path, target ) );
        fields.Children.AddRange( [ _setting, _tag, Shortcuts(), _summary, _error ] );
        Content = Forms.ScrollingForm( [], apply, fields );
    }

    private LanguageMode? SelectedMode => ( _setting.SelectedItem as ViewChoice<LanguageMode> )?.Value;

    private static LanguageMode InitialMode( string? current ) => current is null ? LanguageMode.Inherit : current.Length == 0 ? LanguageMode.Unknown : LanguageMode.Tag;

    private ViewChoice<LanguageMode> Mode( LanguageMode mode ) => _modes.Single( choice => choice.Value == mode );

    /// <summary>Names the file and target, explains the scope and shows the inherited and conflicting languages.</summary>
    private static IEnumerable<Control> TargetDescription( string path, SourceLanguageTarget target )
    {
        var file = new TextBlock
        {
            Text = path,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Classes = { StudioClasses.Muted }
        };
        Describe( file, path );
        yield return file;

        var targetLabel = new TextBlock
        {
            Text = ControlsText.Format( SourceEditingText.Source3,
                target.Document ? SourceEditingText.CurrentHtmlFileTarget : ControlsText.Format( SourceEditingText.ElementTarget, target.Name ),
                target.Id is null ? "" : ControlsText.Format( SourceEditingText.ElementIdSuffix, target.Id ),
                target.Line,
                target.Column ),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Describe( targetLabel, targetLabel.Text );
        yield return targetLabel;

        yield return WrappedText( SourceEditingText.AppliesToThisTargetAndItsDescendantsInThis );
        if ( target.Language is not null && target.XmlLanguage is not null && !target.Language.Equals( target.XmlLanguage, StringComparison.OrdinalIgnoreCase ) )
        {
            yield return new TextBlock
            {
                Text = SourceEditingText.ExistingLangAndXmlLangDisagreeApplyingATag,
                TextWrapping = TextWrapping.Wrap,
                Classes = { StudioClasses.FileError }
            };
        }

        yield return new TextBlock
        {
            Text = ControlsText.Format( SourceEditingText.InheritedXHTMLLanguage, target.InheritedLanguage is null ? SourceEditingText.NoLanguageDeclared : target.InheritedLanguage.Length == 0 ? SourceEditingText.UnknownLanguage : target.InheritedLanguage ),
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.Muted }
        };
    }

    /// <summary>Common Serbian scripts fill the tag field and switch to an explicit tag.</summary>
    private WrapPanel Shortcuts()
    {
        var shortcuts = WrappingRow();
        foreach ( var ( label, value ) in new[]
        {
            ( SourceEditingText.SerbianLatin, SerbianLatinTag ), ( SourceEditingText.SerbianCyrillic, SerbianCyrillicTag )
        } )
        {
            var button = new Button
            {
                Content = label
            };
            button.Click += ( _, _ ) =>
            {
                _setting.SelectedItem = Mode( LanguageMode.Tag );
                _tag.Text = value;
            };
            shortcuts.Children.Add( button );
        }
        return shortcuts;
    }

    private void RefreshMode()
    {
        var mode = SelectedMode;
        _tag.IsEnabled = mode == LanguageMode.Tag;
        _error.IsVisible = false;
        _summary.Text = mode switch
        {
            LanguageMode.Inherit => SourceEditingText.RemoveThisTargetSLanguageAttributesAndUseIts,
            LanguageMode.Unknown => SourceEditingText.SetBothLanguageAttributesToEmptyExplicitlyMarkingThis,
            _ => SourceEditingText.SetBothLangAndXmlLangOnThisTarget
        };
    }

    private void Apply()
    {
        try
        {
            Close( ValidatedSetting() );
        }
        catch ( InvalidDataException ex )
        {
            _error.Text = ex.Message;
            _error.IsVisible = true;
            UpdateLayout();
            _error.BringIntoView();
            _tag.Focus();
        }
    }

    private LanguageSetting ValidatedSetting()
    {
        if ( SelectedMode is not { } mode )
        {
            throw new InvalidDataException( SourceEditingText.ChooseALanguageSetting );
        }

        if ( mode != LanguageMode.Inherit && !_canSet )
        {
            throw new InvalidDataException( SourceEditingText.TheActiveProfileDoesNotPermitLanguageAttributesHere );
        }

        return new( mode, mode == LanguageMode.Tag ? LanguageTag.Normalize( ( _tag.Text ?? "" ).Trim() ) : null );
    }
}
