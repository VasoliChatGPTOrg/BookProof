using Avalonia.Layout;

namespace BookProof.App.Dialogs;

internal sealed class LanguageDialog : StudioDialog
{
    private const string SerbianLatinTag = "sr-Latn";
    private const string SerbianCyrillicTag = "sr-Cyrl";

    internal LanguageDialog( string path, SourceLanguageTarget target, bool canSet )
    {
        Classes.Add( "studio-language-dialog" );
        Name = "StudioLanguageDialog";
        Title = target.Document ? UiText.CurrentHTMLDocumentLanguage : UiText.ElementLanguage;
        var current = target.Language ?? target.XmlLanguage;
        var initial = current is null ? LanguageMode.Inherit : current.Length == 0 ? LanguageMode.Unknown : LanguageMode.Tag;
        ViewChoice<LanguageMode>[] modes =
        [
            new( LanguageMode.Tag, UiText.LanguageTagMode ),
            new( LanguageMode.Inherit, UiText.InheritFromParent ),
            new( LanguageMode.Unknown, UiText.UnknownLanguageMode )
        ];
        var setting = Register( "LanguageMode", new ComboBox
        {
            ItemsSource = modes,
            SelectedItem = modes.Single( choice => choice.Value == initial ),
            HorizontalAlignment = HorizontalAlignment.Stretch
        }, UiText.LanguageSetting );
        LanguageMode? SelectedMode() => ( setting.SelectedItem as ViewChoice<LanguageMode> )?.Value;
        var tag = Register( "LanguageTag", new TextBox
        {
            Text = current ?? "",
            PlaceholderText = UiText.SrLatnSrCyrlEnGB
        }, UiText.BCP47LanguageTag );
        var summary = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-muted" }
        };
        var error = Register( "LanguageError", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
            Classes = { "studio-file-error" }
        }, UiText.LanguageValidationError );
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
                setting.SelectedItem = modes[ 0 ];
                tag.Text = value;
            };
            shortcuts.Children.Add( button );
        }
        void Refresh()
        {
            var mode = SelectedMode();
            tag.IsEnabled = mode == LanguageMode.Tag;
            error.IsVisible = false;
            summary.Text = mode == LanguageMode.Inherit ? UiText.RemoveThisTargetSLanguageAttributesAndUseIts : mode == LanguageMode.Unknown ? UiText.SetBothLanguageAttributesToEmptyExplicitlyMarkingThis : UiText.SetBothLangAndXmlLangOnThisTarget;
        }
        setting.SelectionChanged += ( _, _ ) => Refresh();
        tag.PropertyChanged += ( _, args ) =>
        {
            if ( args.Property == TextBox.TextProperty )
            {
                error.IsVisible = false;
            }
        };
        Refresh();
        var apply = Register( "LanguageApply", new Button
        {
            Content = UiText.ApplyToTarget,
            IsDefault = true,
            Classes = { "studio-primary" }
        }, UiText.ApplyLanguageToTarget );
        var cancel = CancelButton();
        apply.Click += ( _, _ ) =>
        {
            try
            {
                if ( SelectedMode() is not { } mode )
                {
                    throw new InvalidDataException( UiText.ChooseALanguageSetting );
                }

                if ( mode != LanguageMode.Inherit && !canSet )
                {
                    throw new InvalidDataException( UiText.TheActiveProfileDoesNotPermitLanguageAttributesHere );
                }

                Close( new LanguageSetting( mode, mode == LanguageMode.Tag ? BookProof.Core.LanguageTag.Normalize( ( tag.Text ?? "" ).Trim() ) : null ) );
            }
            catch ( InvalidDataException ex )
            {
                error.Text = ex.Message;
                error.IsVisible = true;
                UpdateLayout();
                error.BringIntoView();
                tag.Focus();
            }
        };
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
        var file = new TextBlock
        {
            Text = path,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Classes = { "studio-muted" }
        };
        Describe( file, path );
        var inherited = new TextBlock
        {
            Text = UiText.Format( UiText.InheritedXHTMLLanguage, target.InheritedLanguage is null ? UiText.NoLanguageDeclared : target.InheritedLanguage.Length == 0 ? UiText.UnknownLanguage : target.InheritedLanguage ),
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-muted" }
        };
        var fields = new StackPanel
        {
            Margin = new Thickness( 24, 18 ),
            Spacing = 10,
            Children =
            {
                file,
                targetLabel,
                new TextBlock
                {
                    Text = UiText.AppliesToThisTargetAndItsDescendantsInThis,
                    TextWrapping = TextWrapping.Wrap
                },
                inherited,
                setting,
                tag,
                shortcuts,
                summary,
                error
            }
        };
        if ( target.Language is not null && target.XmlLanguage is not null && !target.Language.Equals( target.XmlLanguage, StringComparison.OrdinalIgnoreCase ) )
        {
            fields.Children.Insert( 3, new TextBlock
            {
                Text = UiText.ExistingLangAndXmlLangDisagreeApplyingATag,
                TextWrapping = TextWrapping.Wrap,
                Classes = { "studio-file-error" }
            } );
        }

        var actions = StudioControls.Row( cancel, apply );
        actions.Margin = new Thickness( 24, 8, 24, 20 );
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetRow( actions, 1 );
        Content = new Grid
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
