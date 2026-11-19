using Avalonia.Layout;

namespace BookProof.App.Dialogs;

internal sealed class LanguageDialog : StudioDialog
{
    private const string SerbianLatinTag = "sr-Latn";
    private const string SerbianCyrillicTag = "sr-Cyrl";

    private readonly ViewChoice<LanguageMode>[] _modes =
    [
        new( LanguageMode.Tag, UiText.LanguageTagMode ),
        new( LanguageMode.Inherit, UiText.InheritFromParent ),
        new( LanguageMode.Unknown, UiText.UnknownLanguageMode )
    ];

    private readonly bool _canSet;
    private readonly ComboBox _setting;
    private readonly TextBox _tag;
    private readonly TextBlock _summary, _error;

    internal LanguageDialog( string path, SourceLanguageTarget target, bool canSet )
    {
        _canSet = canSet;
        Classes.Add( "studio-language-dialog" );
        Name = "StudioLanguageDialog";
        Title = target.Document ? UiText.CurrentHTMLDocumentLanguage : UiText.ElementLanguage;
        var current = target.Language ?? target.XmlLanguage;
        _setting = Register( "LanguageMode", new ComboBox
        {
            ItemsSource = _modes,
            SelectedItem = Mode( InitialMode( current ) ),
            HorizontalAlignment = HorizontalAlignment.Stretch
        }, UiText.LanguageSetting );
        _tag = Register( "LanguageTag", new TextBox
        {
            Text = current ?? "",
            PlaceholderText = UiText.SrLatnSrCyrlEnGB
        }, UiText.BCP47LanguageTag );
        _summary = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-muted" }
        };
        _error = Register( "LanguageError", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
            Classes = { "studio-file-error" }
        }, UiText.LanguageValidationError );
        _setting.SelectionChanged += ( _, _ ) => RefreshMode();
        _tag.PropertyChanged += ( _, args ) =>
        {
            if ( args.Property == TextBox.TextProperty )
            {
                _error.IsVisible = false;
            }
        };
        RefreshMode();

        var apply = Register( "LanguageApply", new Button
        {
            Content = UiText.ApplyToTarget,
            IsDefault = true,
            Classes = { "studio-primary" }
        }, UiText.ApplyLanguageToTarget );
        apply.Click += ( _, _ ) => Apply();
        var fields = new StackPanel
        {
            Classes = { "studio-dialog-fields" }
        };
        fields.Children.AddRange( TargetDescription( path, target ) );
        fields.Children.AddRange( [ _setting, _tag, Shortcuts(), _summary, _error ] );
        Content = Layout( fields, CancelButton(), apply );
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
            Classes = { "studio-muted" }
        };
        Describe( file, path );
        yield return file;

        var targetLabel = new TextBlock
        {
            Text = UiText.Format( UiText.Source3,
                target.Document ? UiText.CurrentHtmlFileTarget : UiText.Format( UiText.ElementTarget, target.Name ),
                target.Id is null ? "" : UiText.Format( UiText.ElementIdSuffix, target.Id ),
                target.Line,
                target.Column ),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Describe( targetLabel, targetLabel.Text );
        yield return targetLabel;

        yield return new TextBlock
        {
            Text = UiText.AppliesToThisTargetAndItsDescendantsInThis,
            TextWrapping = TextWrapping.Wrap
        };
        if ( target.Language is not null && target.XmlLanguage is not null && !target.Language.Equals( target.XmlLanguage, StringComparison.OrdinalIgnoreCase ) )
        {
            yield return new TextBlock
            {
                Text = UiText.ExistingLangAndXmlLangDisagreeApplyingATag,
                TextWrapping = TextWrapping.Wrap,
                Classes = { "studio-file-error" }
            };
        }

        yield return new TextBlock
        {
            Text = UiText.Format( UiText.InheritedXHTMLLanguage, target.InheritedLanguage is null ? UiText.NoLanguageDeclared : target.InheritedLanguage.Length == 0 ? UiText.UnknownLanguage : target.InheritedLanguage ),
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-muted" }
        };
    }

    /// <summary>Common Serbian scripts fill the tag field and switch to an explicit tag.</summary>
    private StackPanel Shortcuts()
    {
        var shortcuts = StudioControls.Row();
        foreach ( var ( label, value ) in new[]
        {
            ( UiText.SerbianLatin, SerbianLatinTag ), ( UiText.SerbianCyrillic, SerbianCyrillicTag )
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
            LanguageMode.Inherit => UiText.RemoveThisTargetSLanguageAttributesAndUseIts,
            LanguageMode.Unknown => UiText.SetBothLanguageAttributesToEmptyExplicitlyMarkingThis,
            _ => UiText.SetBothLangAndXmlLangOnThisTarget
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
            throw new InvalidDataException( UiText.ChooseALanguageSetting );
        }

        if ( mode != LanguageMode.Inherit && !_canSet )
        {
            throw new InvalidDataException( UiText.TheActiveProfileDoesNotPermitLanguageAttributesHere );
        }

        return new( mode, mode == LanguageMode.Tag ? BookProof.Core.LanguageTag.Normalize( ( _tag.Text ?? "" ).Trim() ) : null );
    }

    private static Grid Layout( Control fields, Button cancel, Button apply )
    {
        var actions = StudioControls.Row( cancel, apply );
        actions.Classes.Add( "studio-dialog-actions" );
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetRow( actions, 1 );
        return new Grid
        {
            RowDefinitions = new( "*,Auto" ),
            Children =
            {
                new ScrollViewer
                {
                    Content = fields
                },
                actions
            }
        };
    }
}
