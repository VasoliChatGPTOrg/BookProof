# Structural keys in Design

Enter resolves the XHTML block and its parent at the caret. It splits ordinary paragraphs in place and partitions the nearest list item when the primary paragraph or its text is selected. A terminal empty top-level item exits to a paragraph after its list. A terminal empty nested item uses the list outdent operation. Heading edges create a body paragraph, an empty heading becomes a paragraph, and a heading split retains the heading level. Description terms can start a definition. Table cell text can become two paragraphs inside that cell.

Shift+Enter inserts a local `br`. A trailing hyperlink continues outside the link. Preformatted text uses literal line breaks. Captions use a local line break, and ordinary flow containers with leaf text can receive two inner paragraphs. Enter on a compatible Design range first removes that range and then resolves the resulting caret in one draft edit.

The editor refuses ambiguous mixed direct text with nested block children and ranges through protected identities, foreign markup, or unrelated resources. The rendered view edits leaf text blocks. Compound containers retain their own identity and can be edited through their local block or in Code.
