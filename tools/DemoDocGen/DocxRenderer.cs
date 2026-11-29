using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace DemoDocGen;

public static class DocxRenderer
{
    public static void Render(IReadOnlyList<Block> blocks, string outputPath)
    {
        using var doc = WordprocessingDocument.Create(outputPath, WordprocessingDocumentType.Document);
        var main = doc.AddMainDocumentPart();
        main.AddNewPart<StyleDefinitionsPart>().Styles = BuildStyles();

        var body = new Body();
        foreach (var block in blocks)
        {
            body.Append(block.Kind switch
            {
                BlockKind.Heading1 => StyledParagraph("Heading1", block.Text),
                BlockKind.Heading2 => StyledParagraph("Heading2", block.Text),
                BlockKind.Bullet => StyledParagraph(null, "• " + block.Text),
                BlockKind.PageBreak => new Paragraph(new Run(new Break { Type = BreakValues.Page })),
                _ => StyledParagraph(null, block.Text),
            });
        }
        body.Append(new SectionProperties(new PageMargin { Top = 1134, Bottom = 1134, Left = 1134, Right = 1134 }));
        main.Document = new Document(body);
        main.Document.Save();
    }

    private static Paragraph StyledParagraph(string? styleId, string text)
    {
        var paragraph = new Paragraph(new Run(new Text(text) { Space = SpaceProcessingModeValues.Preserve }));
        if (styleId is not null)
            paragraph.ParagraphProperties = new ParagraphProperties(new ParagraphStyleId { Val = styleId });
        return paragraph;
    }

    private static Styles BuildStyles()
    {
        static Style Make(string id, string name, int sizeHalfPoints, bool bold, string? color, int spaceBefore, int spaceAfter, bool isDefault = false)
        {
            var runProps = new StyleRunProperties(new RunFonts { Ascii = "Calibri", HighAnsi = "Calibri" }, new FontSize { Val = sizeHalfPoints.ToString() });
            if (bold) runProps.Append(new Bold());
            if (color is not null) runProps.Append(new Color { Val = color });
            var style = new Style(
                new StyleName { Val = name },
                new StyleParagraphProperties(new SpacingBetweenLines { Before = spaceBefore.ToString(), After = spaceAfter.ToString() }),
                runProps)
            { Type = StyleValues.Paragraph, StyleId = id, Default = isDefault };
            if (!isDefault) style.Append(new BasedOn { Val = "Normal" });
            return style;
        }

        return new Styles(
            Make("Normal", "Normal", 22, bold: false, color: null, spaceBefore: 0, spaceAfter: 160, isDefault: true),
            Make("Heading1", "heading 1", 36, bold: true, color: "1F3864", spaceBefore: 0, spaceAfter: 240),
            Make("Heading2", "heading 2", 28, bold: true, color: "2E5496", spaceBefore: 240, spaceAfter: 120));
    }
}
