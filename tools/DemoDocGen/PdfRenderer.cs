using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DemoDocGen;

public static class PdfRenderer
{
    public static void Render(string title, IReadOnlyList<Block> blocks, string outputPath)
    {
        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.DefaultTextStyle(x => x.FontSize(11));

                page.Header().PaddingBottom(8).BorderBottom(1).BorderColor(Colors.Grey.Medium)
                    .Row(row =>
                    {
                        row.RelativeItem().Text(title).SemiBold().FontSize(10).FontColor(Colors.Grey.Darken2);
                        row.RelativeItem().AlignRight().Text("Northwind Dynamics Ltd.").FontSize(10).FontColor(Colors.Grey.Darken2);
                    });

                page.Content().PaddingTop(10).Column(column =>
                {
                    column.Spacing(6);
                    foreach (var block in blocks)
                    {
                        switch (block.Kind)
                        {
                            case BlockKind.Heading1:
                                column.Item().PaddingBottom(6).Text(block.Text).FontSize(20).Bold().FontColor(Colors.Blue.Darken3);
                                break;
                            case BlockKind.Heading2:
                                column.Item().PaddingTop(8).Text(block.Text).FontSize(14).Bold().FontColor(Colors.Blue.Darken2);
                                break;
                            case BlockKind.Paragraph:
                                column.Item().Text(block.Text).LineHeight(1.35f);
                                break;
                            case BlockKind.Bullet:
                                column.Item().PaddingLeft(12).Row(row =>
                                {
                                    row.ConstantItem(14).Text("•");
                                    row.RelativeItem().Text(block.Text).LineHeight(1.35f);
                                });
                                break;
                            case BlockKind.Numbered:
                                column.Item().PaddingLeft(12).Text(block.Text).LineHeight(1.35f);
                                break;
                            case BlockKind.PageBreak:
                                column.Item().PageBreak();
                                break;
                        }
                    }
                });

                page.Footer().PaddingTop(6).BorderTop(1).BorderColor(Colors.Grey.Medium).AlignCenter().Text(text =>
                {
                    text.DefaultTextStyle(x => x.FontSize(9).FontColor(Colors.Grey.Darken2));
                    text.Span("Page ");
                    text.CurrentPageNumber();
                    text.Span(" of ");
                    text.TotalPages();
                });
            });
        }).GeneratePdf(outputPath);
    }
}
