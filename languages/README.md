# Interface languages (#521)

One file for each language, `<catalog culture>.txt`, with a line for each entry: `Catalog.Key`, a tab and the text. Only
`tools/BookProof.Catalogs import` writes them. The applications carry them compressed; English and Serbian are resources of the
modules. See [localization](../docs/design/localization.md) and the [translator's guide](../docs/design/translation-guide.md).
