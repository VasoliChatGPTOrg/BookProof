# Source completion

One popup serves the Code editor, the Code side of Split and every resource editor. `source-complete`
(Ctrl/Cmd+Space) always asks for suggestions; `source-auto-complete` keeps the *Complete While Typing* preference
with the workspace. Nothing is inserted until a suggestion is chosen, an insertion is one Undo step of the draft,
and the committed book is never changed. Suggestions come only from the open project: no network, no book scripts.

## Supported contexts

| Resource | Context | Suggestions | Typing trigger |
| --- | --- | --- | --- |
| XHTML | Element name after `<` or `</` | Elements the profile allows where the caret is; the open element to close | `<`, `</` |
| XHTML | Attribute name | Attributes the profile allows, without those already present | Space inside a tag |
| XHTML | `class`, `id`, `href`, `src`, `aria-labelledby`, `aria-describedby` value | Profile, book and stylesheet classes; IDs; local resources and fragment targets | Opening quote |
| XHTML | `style` attribute value | CSS properties and keywords, as in a declaration block | On request |
| XHTML | `style` element text | Everything a stylesheet offers | On request |
| CSS | Property name in a declaration block | Properties the editor knows, and custom properties declared in the book | First letter or `-` of a declaration |
| CSS | Value after `:` | The property's keywords and `inherit`, `initial`, `unset` | Space after `:` |
| CSS | Inside `var(` | Custom properties declared in the book's stylesheets or the text being edited | On request |
| CSS | Inside `url(` | Local resources relative to the stylesheet | On request |
| CSS | Selector | Classes after `.`, IDs after `#`, profile elements otherwise; also inside `@media` and `@supports` | On request |
| CSS | At-rule | `@charset`, `@font-face`, `@import`, `@media`, `@namespace`, `@page`, `@supports` | `@` |

Prose, comments, CDATA, declarations, processing instructions, strings, composed (IME) input and read-only sources
never trigger or offer completion.

## Known limits

- The CSS vocabulary (`CssVocabulary` in Core/Markup) is a writing aid, not a validator: a property or keyword it
  does not list is not thereby invalid, and lengths, numbers and colors beyond the basic named ones are typed by hand.
- Pseudo-classes and pseudo-elements, attribute selectors and `@keyframes` names are not suggested.
- OPF, NCX, SVG and MathML sources have no completion yet ([#408](https://github.com/VasoliChatGPTOrg/BookProof/issues/408)).
- Typing looks at the last `SourceCompletion.TypingLookback` characters; a tag or declaration longer than that is
  completed on request only.
