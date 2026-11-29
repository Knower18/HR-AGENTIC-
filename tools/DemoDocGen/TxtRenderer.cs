using System.Text;

namespace DemoDocGen;

public static class TxtRenderer
{
    public static void Render(IReadOnlyList<Block> blocks, string outputPath)
    {
        var sb = new StringBuilder();
        var page = 1;
        foreach (var block in blocks)
        {
            switch (block.Kind)
            {
                case BlockKind.Heading1: sb.AppendLine("# " + block.Text).AppendLine(); break;
                case BlockKind.Heading2: sb.AppendLine("## " + block.Text).AppendLine(); break;
                case BlockKind.Bullet: sb.AppendLine("- " + block.Text); break;
                case BlockKind.Numbered: sb.AppendLine(block.Text); break;
                case BlockKind.Paragraph: sb.AppendLine(block.Text).AppendLine(); break;
                case BlockKind.PageBreak: sb.AppendLine().AppendLine($"--- Page {++page} ---").AppendLine(); break;
            }
        }
        File.WriteAllText(outputPath, sb.ToString().TrimEnd() + Environment.NewLine, new UTF8Encoding(false));
    }
}
