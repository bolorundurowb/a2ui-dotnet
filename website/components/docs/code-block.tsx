import { codeToHtml } from 'shiki'
import { CopyButton } from './copy-button'

const LABELS: Record<string, string> = {
  csharp: 'C#',
  powershell: 'PowerShell',
  json: 'JSON',
  shell: 'Shell',
  bash: 'Shell',
}

export const SHIKI_THEMES = { light: 'github-light-high-contrast', dark: 'github-dark-high-contrast' } as const

export async function CodeBlock({ code, lang, title }: { code: string; lang: string; title?: string }) {
  const language = lang === 'shell' ? 'bash' : lang || 'text'
  const html = await codeToHtml(code, {
    lang: language,
    themes: SHIKI_THEMES,
    defaultColor: false,
  })
  const label = title ?? LABELS[lang] ?? (lang || 'Text')

  return (
    <figure className="my-6 overflow-hidden rounded-xl border bg-code">
      <figcaption className="flex items-center justify-between border-b bg-card/60 py-1.5 pr-1.5 pl-4">
        <span className="font-mono text-xs text-muted-foreground">{label}</span>
        <CopyButton code={code} label={label} />
      </figcaption>
      <div
        className="overflow-x-auto"
        // Keyboard users need to scroll long lines without leaving the article.
        tabIndex={0}
        role="region"
        aria-label={`${label} code, scrollable`}
        dangerouslySetInnerHTML={{ __html: html }}
      />
    </figure>
  )
}
