import { Pipe, PipeTransform, inject } from '@angular/core';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';

function escapeHtml(text: string): string {
  return text
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;');
}

function inline(text: string): string {
  return text
    .replace(/`([^`]+)`/g, '<code>$1</code>')
    .replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>')
    .replace(/(^|[\s(])\*([^*\n]+)\*(?=[\s).,;:!?]|$)/g, '$1<em>$2</em>');
}

/**
 * "Markdown-ish" renderer for assistant replies: escapes HTML first, then supports line breaks,
 * **bold**, `code`, "- " bullet lists, numbered lists and "### " headings. Deliberately tiny so it
 * is easy to reason about and safe (everything is escaped before tags are added).
 */
@Pipe({ name: 'simpleMarkdown' })
export class SimpleMarkdownPipe implements PipeTransform {
  private readonly sanitizer = inject(DomSanitizer);

  transform(value: string | null | undefined): SafeHtml {
    if (!value) {
      return '';
    }
    const lines = escapeHtml(value).split(/\r?\n/);
    const out: string[] = [];
    let list: 'ul' | 'ol' | null = null;

    const closeList = (): void => {
      if (list) {
        out.push(`</${list}>`);
        list = null;
      }
    };

    for (const raw of lines) {
      const line = raw.trimEnd();
      const bullet = /^\s*[-*•]\s+(.*)$/.exec(line);
      const numbered = /^\s*\d+[.)]\s+(.*)$/.exec(line);
      const heading = /^\s*#{1,4}\s+(.*)$/.exec(line);

      if (bullet) {
        if (list !== 'ul') {
          closeList();
          out.push('<ul>');
          list = 'ul';
        }
        out.push(`<li>${inline(bullet[1])}</li>`);
      } else if (numbered) {
        if (list !== 'ol') {
          closeList();
          out.push('<ol>');
          list = 'ol';
        }
        out.push(`<li>${inline(numbered[1])}</li>`);
      } else if (heading) {
        closeList();
        out.push(`<p><strong>${inline(heading[1])}</strong></p>`);
      } else if (line.trim() === '') {
        closeList();
        out.push('<br>');
      } else {
        closeList();
        out.push(`<p>${inline(line)}</p>`);
      }
    }
    closeList();

    return this.sanitizer.bypassSecurityTrustHtml(out.join(''));
  }
}
