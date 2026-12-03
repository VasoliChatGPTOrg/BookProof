# Source completion

One popup serves the Code editor, the Code side of Split and every resource editor (stylesheets, the package
document, the NCX and SVG images). `source-complete`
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
| OPF, NCX, SVG, MathML | Element name after `<` or `</` | Elements the format allows inside the open element, under the prefix in scope; Dublin Core inside package metadata; the open element to close | `<`, `</` |
| OPF, NCX, SVG, MathML | Attribute name | The element's attributes and the format's common ones, without those already present | Space inside a tag |
| OPF | `idref`, `toc`, `fallback`, `media-overlay` value | IDs of the manifest items in the draft being edited | Opening quote |
| OPF, NCX, SVG | `href`, `src`, `xlink:href` value | Local resources relative to the resource; fragment targets where the format links into documents | Opening quote |
| OPF, NCX, SVG, MathML | Enumerated value (`media-type`, `properties`, `linear`, `fill-rule`, `display`, …) | The values the format defines; space-separated lists complete their last token | Opening quote |
| XHTML | `epub:type` value | EPUB structural semantics terms, as a token list | Opening quote |

Prose, comments, CDATA, declarations, processing instructions, strings, composed (IME) input and read-only sources
never trigger or offer completion.

## Known limits

- The CSS vocabulary (`CssVocabulary` in Core/Markup) is a writing aid, not a validator: a property or keyword it
  does not list is not thereby invalid, and lengths, numbers and colors beyond the basic named ones are typed by hand.
- Pseudo-classes and pseudo-elements, attribute selectors and `@keyframes` names are not suggested.
- The XML vocabularies (`XmlVocabulary` in Core/Markup/Vocabularies) follow the namespace an element is in, so an
  element whose namespace is not declared in scope is not offered. A package, NCX or SVG file whose root has no
  namespace yet is recognized by its extension. The package and NCX follow their structure; SVG and MathML list the
  commonly used elements and offer each inside any other. EPUB 2 and EPUB 3 package names are offered together, and
  the active validation profile does not narrow these vocabularies.
- Vocabulary names are a writing aid too: an element, attribute or value they do not list is not thereby invalid.
- Typing looks at the last `SourceCompletion.TypingLookback` characters; a tag or declaration longer than that is
  completed on request only.
