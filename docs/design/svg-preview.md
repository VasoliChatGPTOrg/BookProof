# SVG in Design

Design, Split, and Compare render SVG files from the EPUB archive and namespaced SVG elements in XHTML. Shapes, paths, transforms, clipping, fills, strokes, gradients, text, opacity, and common sizing and viewBox settings use the Svg.Skia renderer. SVG cover wrappers can use `href` or `xlink:href` for a local PNG, JPEG, GIF, or WebP image. Local fragment links stay inside the SVG preview.

The preview renders at the current document zoom within its raster size limit. An embedded SVG uses the same atomic media placement as an embedded image. The preview uses fonts exposed by the platform renderer. Font imports, scripts, event handlers, external links, and unsupported SVG elements are excluded from the rendering copy. Complex inline text and vector markup remain available in Code. The native fallback links to Code for unreadable or unsupported resources.

SVG previews are derived from package resources and the current XHTML render. Saving and exporting retain the original SVG sources and references.
