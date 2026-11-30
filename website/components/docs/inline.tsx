import Link from 'next/link'
import { Fragment, type ReactNode } from 'react'
import { ROUTE_BY_SOURCE } from '@/lib/nav'
import { blobUrl } from '@/lib/site'

const TOKEN = /`([^`]+)`|\[((?:[^\[\]`]|`[^`]*`)+)\]\(([^)\s]+)\)|\*\*(.+?)\*\*/g

function joinPath(base: string, relative: string) {
  const parts = base.split('/').slice(0, -1)
  for (const segment of relative.split('/')) {
    if (segment === '..') parts.pop()
    else if (segment !== '.' && segment !== '') parts.push(segment)
  }
  return parts.join('/')
}

/** Resolve a repository-relative link to a site route, or to the file on GitHub. */
export function resolveHref(href: string, sourcePath: string) {
  if (/^https?:\/\//.test(href)) return { href, external: true }
  if (href.startsWith('#')) return { href, external: false }
  const [target, hash] = href.split('#')
  const resolved = joinPath(sourcePath, target)
  const route = ROUTE_BY_SOURCE[resolved]
  if (route) return { href: hash ? `${route}#${hash}` : route, external: false }
  return { href: blobUrl(resolved) + (hash ? `#${hash}` : ''), external: true }
}

export const linkClass =
  'font-medium text-primary underline decoration-primary/35 underline-offset-[3px] transition-colors hover:decoration-primary'

export function Inline({ text, source }: { text: string; source: string }) {
  const nodes: ReactNode[] = []
  let last = 0
  let key = 0
  for (const match of text.matchAll(TOKEN)) {
    const index = match.index ?? 0
    if (index > last) nodes.push(text.slice(last, index))
    const [, code, linkText, href, bold] = match
    if (code !== undefined) {
      nodes.push(
        <code
          key={key++}
          className="rounded-md border bg-code px-1.5 py-0.5 font-mono text-[0.85em] [overflow-wrap:anywhere]"
        >
          {code}
        </code>,
      )
    } else if (linkText !== undefined) {
      const target = resolveHref(href, source)
      const content = <Inline text={linkText} source={source} />
      nodes.push(
        target.external ? (
          <a key={key++} href={target.href} target="_blank" rel="noreferrer noopener" className={linkClass}>
            {content}
            <span className="sr-only"> (opens in a new tab)</span>
          </a>
        ) : (
          <Link key={key++} href={target.href} className={linkClass}>
            {content}
          </Link>
        ),
      )
    } else if (bold !== undefined) {
      nodes.push(
        <strong key={key++} className="font-semibold">
          <Inline text={bold} source={source} />
        </strong>,
      )
    }
    last = index + match[0].length
  }
  if (last < text.length) nodes.push(text.slice(last))
  return (
    <>
      {nodes.map((node, i) => (
        <Fragment key={i}>{node}</Fragment>
      ))}
    </>
  )
}
