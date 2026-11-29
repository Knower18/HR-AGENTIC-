namespace DemoDocGen;

public enum BlockKind { Heading1, Heading2, Paragraph, Bullet, Numbered, PageBreak }

public sealed record Block(BlockKind Kind, string Text);

/// <summary>Minimal Markdown reader: #, ##, "- ", "1. ", paragraphs and ---pagebreak--- markers.</summary>
public static class MarkdownParser
{
    public static List<Block> Parse(string markdown)
    {
        var blocks = new List<Block>();
        var paragraph = new List<string>();

        void FlushParagraph()
        {
            if (paragraph.Count == 0) return;
            blocks.Add(new Block(BlockKind.Paragraph, string.Join(" ", paragraph)));
            paragraph.Clear();
        }

        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Length == 0) { FlushParagraph(); continue; }

            if (line.Trim() == "---pagebreak---") { FlushParagraph(); blocks.Add(new Block(BlockKind.PageBreak, "")); }
            else if (line.StartsWith("## ")) { FlushParagraph(); blocks.Add(new Block(BlockKind.Heading2, line[3..].Trim())); }
            else if (line.StartsWith("# ")) { FlushParagraph(); blocks.Add(new Block(BlockKind.Heading1, line[2..].Trim())); }
            else if (line.StartsWith("- ")) { FlushParagraph(); blocks.Add(new Block(BlockKind.Bullet, line[2..].Trim())); }
            else if (IsNumbered(line)) { FlushParagraph(); blocks.Add(new Block(BlockKind.Numbered, line.Trim())); }
            else paragraph.Add(line.Trim());
        }

        FlushParagraph();
        return blocks;
    }

    private static bool IsNumbered(string line)
    {
        var dot = line.IndexOf(". ", StringComparison.Ordinal);
        return dot > 0 && dot <= 3 && line[..dot].All(char.IsDigit);
    }
}
